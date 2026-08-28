using System;

namespace CS16Importer
{
    /// <summary>Filename-based guess for <see cref="BspMapKind"/>.</summary>
    public static class BspMapKindUtil
    {
        /// <summary>Map name prefixes that mean "timed run map".</summary>
        static readonly string[] RunPrefixes = { "bhop_", "surf_", "kz_", "xc_", "trikz_" };

        /// <summary>
        /// Guesses the kind from a map name or .bsp path. GoldSrc has no in-file marker for
        /// this, so the community naming convention is the only signal available; the user
        /// can always override the result in the importer window.
        /// </summary>
        public static BspMapKind Guess(string mapNameOrPath)
        {
            if (string.IsNullOrEmpty(mapNameOrPath)) return BspMapKind.Normal;

            string name = mapNameOrPath.Replace('\\', '/');
            int slash = name.LastIndexOf('/');
            if (slash >= 0) name = name.Substring(slash + 1);
            if (name.EndsWith(".bsp", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4);

            foreach (var p in RunPrefixes)
                if (name.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                    return BspMapKind.Bhop;

            return BspMapKind.Normal;
        }
    }
}
