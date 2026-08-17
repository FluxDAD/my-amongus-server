#nullable enable

using System;
using System.Linq;
using Impostor.Api.Config;
using Impostor.Api.Innersloth;
using Impostor.Api.Innersloth.Customization;
using Impostor.Server.Http;
using Impostor.Server.Net;
using Microsoft.Extensions.Options;
using Xunit;

namespace Impostor.Tests
{
    public class MemeServerTests
    {
        private static readonly ConnectorTarget Target = new("Meme Server", "http", "memes.example.com", 22023);

        [Fact]
        public void MemeCodesAreValidGameCodes()
        {
            Assert.NotEmpty(MemeGameCodes.Codes);

            foreach (var code in MemeGameCodes.Codes)
            {
                Assert.Equal(6, code.Length);
                Assert.Equal(code, code.ToUpperInvariant());
                Assert.Equal(code, GameCodeParser.IntToGameName(GameCodeParser.GameNameToInt(code)));
            }
        }

        [Fact]
        public void MemeCodesAreUnique()
        {
            Assert.Equal(MemeGameCodes.Codes.Length, MemeGameCodes.Codes.Distinct().Count());
        }

        [Fact]
        public void FactoryCreatesMemeCode()
        {
            var factory = new GameCodeFactory(CreateOptions(new MemeServerConfig()), new EmptyServiceProvider());

            Assert.Contains(factory.Create().Code, MemeGameCodes.Codes);
        }

        [Fact]
        public void FactoryCreatesRandomCodeWhenDisabled()
        {
            var config = new MemeServerConfig { MemeLobbyCodes = false };
            var factory = new GameCodeFactory(CreateOptions(config), new EmptyServiceProvider());

            Assert.Equal(6, factory.Create().Code.Length);
        }

        [Theory]
        [InlineData("hat")]
        [InlineData("Skin")]
        [InlineData("PET")]
        [InlineData("visor")]
        [InlineData("nameplate")]
        public void CosmeticCategoriesAreResolved(string category)
        {
            Assert.True(CosmeticCatalog.TryGetCategory(category, out var cosmetics));
            Assert.NotEmpty(cosmetics);
            Assert.Contains(CosmeticCatalog.Random(cosmetics), cosmetics);
        }

        [Fact]
        public void UnknownCosmeticCategoryIsRejected()
        {
            Assert.False(CosmeticCatalog.TryGetCategory("trousers", out _));
        }

        [Fact]
        public void CosmeticSearchIsCaseInsensitive()
        {
            var hat = CosmeticCatalog.Hats.First();

            Assert.Equal(hat, CosmeticCatalog.Find(CosmeticCatalog.Hats, hat.ToUpperInvariant()));
            Assert.Null(CosmeticCatalog.Find(CosmeticCatalog.Hats, "definitely-not-a-hat"));
        }

        [Fact]
        public void RegionInfoMatchesClientFormat()
        {
            var json = ConnectorBuilder.BuildRegionInfo(Target);

            Assert.Contains("\"$type\": \"StaticHttpRegionInfo, Assembly-CSharp\"", json);
            Assert.Contains("\"CurrentRegionIdx\": 3", json);
            Assert.Contains("\"Name\": \"Meme Server\"", json);
            Assert.Contains("\"PingServer\": \"memes.example.com\"", json);
            Assert.Contains("\"Ip\": \"http://memes.example.com\"", json);
            Assert.Contains("\"Port\": 22023", json);
            Assert.Contains("\"UseDtls\": false", json);
            Assert.Contains("\"TranslateName\": 1003", json);
        }

        [Fact]
        public void BatchFileChecksGameAndWritesRegionFile()
        {
            var batch = ConnectorBuilder.BuildBatchFile(Target);

            Assert.StartsWith("@echo off", batch);
            Assert.Contains("\r\n", batch);
            Assert.Contains("tasklist /FI \"IMAGENAME eq Among Us.exe\"", batch);
            Assert.Contains(@"%USERPROFILE%\AppData\LocalLow\Innersloth\Among Us", batch);
            Assert.Contains("regionInfo.json", batch);
            Assert.Contains("switch the region", batch);
            Assert.DoesNotContain("LowLow", batch);
        }

        [Fact]
        public void BatchFileEscapesRegionInfoForEcho()
        {
            var batch = ConnectorBuilder.BuildBatchFile(Target);

            Assert.Contains(">>\"%REGIONFILE%\" echo.{", batch);

            foreach (var line in batch.Split("\r\n").Where(line => line.StartsWith(">>\"%REGIONFILE%\" echo.", StringComparison.Ordinal)))
            {
                var content = line[">>\"%REGIONFILE%\" echo.".Length..];

                Assert.DoesNotContain("<", content);
                Assert.DoesNotContain(">", content);
                Assert.DoesNotContain("|", content);
            }
        }

        private static IOptions<MemeServerConfig> CreateOptions(MemeServerConfig config)
        {
            return Options.Create(config);
        }

        private sealed class EmptyServiceProvider : IServiceProvider
        {
            public object? GetService(Type serviceType)
            {
                return null;
            }
        }
    }
}
