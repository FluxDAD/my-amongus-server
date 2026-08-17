using System.Collections.Immutable;

namespace Impostor.Server.Net
{
    /// <summary>
    /// A pool of six letter lobby codes based on memes and celebrity names.
    /// </summary>
    /// <remarks>
    /// Among Us only accepts lobby codes that consist of exactly six letters (A-Z), so every entry
    /// is shortened or padded to fit that limit.
    /// </remarks>
    internal static class MemeGameCodes
    {
        /// <summary>
        /// Gets every available meme lobby code.
        /// </summary>
        public static readonly ImmutableArray<string> Codes = ImmutableArray.Create(new[]
        {
            // Among Us memes.
            "AMOGUS", "SUSSUS", "SUSSYB", "IMPOST", "CREWMT", "VENTED", "EJECTD", "SKELDD",
            "MIRAHQ", "POLUSS", "AIRSHP", "FUNGLE", "TASKED", "SABOTG",

            // Classic internet memes.
            "STONKS", "DOGGOS", "CHEEMS", "WOJAKS", "TROLOL", "HARMBE", "NYANCA", "GANGNM",
            "BAZING", "LMAOOO", "ROFLOL", "MONKAS", "PEPEGA", "POGGER", "OMEGAL", "COPIUM",
            "HOPIUM", "RATIOD", "YEETUS", "SKIBID", "RIZZLE", "GIGACH", "DRIPPY", "SIGMAS",
            "OHIOOO", "CRINGE", "BASEDD", "BOOMER", "ZOOMER", "DOOMER", "KARENS", "OBAMNA",
            "RICKED", "ROLLED", "NEVERG", "GONNAG", "DANKME", "MEMERS", "TIKTOK", "VIRALL",
            "GOBLIN", "MOGGED", "BONKED", "FLOPPA", "BINGUS", "GRUMPY", "SHOOKT", "DEEZNU",

            // Cartoon and game characters that live on as memes.
            "MINION", "PIKACH", "MARIOS", "SONICS", "KERMIT", "SPONGE", "SQUIDW", "PATRIC",
            "SHREKS", "DONKEY", "GOLLUM", "MRBEAN", "BATMAN", "GOOFYY", "WALUIG", "YOSHIS",

            // Musicians.
            "LEBRON", "BIEBER", "TAYLOR", "SWIFTY", "RIHANN", "SHAKIR", "BEYONC", "MADONN",
            "EMINEM", "DRAKES", "KANYEW", "ADELES", "SELENA", "ARIANA", "MILEYC", "BRITNE",
            "SNOOPD", "POSTMA", "BILLIE", "LIZZOO", "SIAAAA", "STINGG",

            // Actors and directors.
            "DWAYNE", "CRUISE", "WILLIS", "MORGAN", "KEANUR", "TOMHAN", "LEODIC", "SCARLE",
            "GALGAD", "HENRYC", "DOWNEY", "RUFFAL", "JACKIE", "BRUCEL", "JETLII", "ARNOLD",
            "STALLO", "VINDIE", "STATHA", "ZENDAY", "PEDROP", "TARANT", "SPIELB", "NOLANN",

            // Athletes.
            "RONALD", "MESSII", "NEYMAR", "JORDAN", "SERENA", "FEDERE", "DJOKOV", "USAINB",
            "TYSONS", "PHELPS", "HAMILT", "VERSTA", "TIGERW", "SHAQQQ", "KOBEBR", "MBAPPE",

            // Internet personalities.
            "MRBEAS", "PEWDIE", "NINJAA", "KSIIII", "LOGANP", "JAKEPA", "IBAIII", "XQCXQC",

            // Other household names.
            "OPRAHW", "ELONMK", "KIMKAR", "GORDON", "RAMSAY", "BILLGS", "ZUCKER", "BEZOSJ",
            "DAVIDA", "JIMMYF", "ELLENN", "STEVEJ",
        });
    }
}
