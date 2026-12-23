using System;
using System.Collections.Generic;
using System.IO;

namespace SeasonsRestored.Client
{
    // The game's own summer and winter tree and plant textures. EFT 1.3.5 only ever loads the autumn ones, but the
    // others are still in EscapeFromTarkov_Data (mostly sharedassets771.assets.resS), in the raw form the GPU takes. The
    // table (SeasonTable.Data.cs) says where; the plugin reads them from the user's own files when a raid needs them.
    //
    // The places hold for one game version. So a file of another size, or other bytes at the start of a texture, and
    // that texture is left alone (the raid keeps the game's own).
    internal static partial class GameTextures
    {
        private static string Data => Path.Combine(BepInEx.Paths.GameRootPath, "EscapeFromTarkov_Data");
        private static readonly Dictionary<string, bool> Files = new Dictionary<string, bool>();
        // made by the first Table(): the tables are in another file, and which file's fields are set first isn't fixed
        private static Dictionary<WinterPack.Entry, ulong> _checks;
        private static readonly Dictionary<WinterPack.Entry, bool> Good = new Dictionary<WinterPack.Entry, bool>();

        // the file most of them are in is the one the table was made from
        internal static bool Present => SameFile("sharedassets771.assets.resS");

        internal static bool Usable(WinterPack.Entry entry)
        {
            if (Good.TryGetValue(entry, out var good))
            {
                return good;
            }

            try
            {
                good = SameFile(Path.GetFileName(entry.File)) && Hash(entry) == _checks[entry];
                if (!good)
                {
                    Plugin.Log.LogWarning($"Season textures: {entry.Name} isn't where this version of the mod expects it (another game version?); left as it is.");
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Season textures: can't read {entry.Name}: {e.Message}");
            }

            Good[entry] = good;
            return good;
        }

        private static bool SameFile(string name)
        {
            if (Files.TryGetValue(name, out var same))
            {
                return same;
            }

            try
            {
                var file = new FileInfo(Path.Combine(Data, name));
                same = file.Exists && Sizes.TryGetValue(name, out var size) && file.Length == size;
            }
            catch (Exception)
            {
                same = false;
            }

            if (!same)
            {
                Plugin.Log.LogWarning($"Season textures: {name} isn't the file this version of the mod knows (another game version?); its textures stay as they are.");
            }

            Files[name] = same;
            return same;
        }

        // FNV-1a over the first 4 KB
        private static ulong Hash(WinterPack.Entry entry)
        {
            var start = new byte[Math.Min(4096, entry.Length)];
            using var stream = new FileStream(entry.File, FileMode.Open, FileAccess.Read, FileShare.Read);
            stream.Seek(entry.Offset, SeekOrigin.Begin);
            stream.ReadExactly(start, 0, start.Length);
            var hash = 0xcbf29ce484222325UL;
            foreach (var b in start)
            {
                hash = unchecked((hash ^ b) * 0x100000001b3UL);
            }

            return hash;
        }

        private static (string, WinterPack.Entry, ulong) T(string name, string file, long offset, int width, int height,
            int format, int mips, int depth, int length, ulong check)
        {
            return (name.ToLowerInvariant(), new WinterPack.Entry
            {
                Kind = WinterPack.KindTexture,
                Name = name,
                File = Path.Combine(Data, file),
                Offset = offset,
                Width = width,
                Height = height,
                Format = format,
                Mips = mips,
                Slice = -1,
                Depth = depth,
                Length = length,
            }, check);
        }

        private static Dictionary<string, WinterPack.Entry> Table(params (string Key, WinterPack.Entry Entry, ulong Check)[] rows)
        {
            _checks ??= new Dictionary<WinterPack.Entry, ulong>();
            var table = new Dictionary<string, WinterPack.Entry>();
            foreach (var row in rows)
            {
                table[row.Key] = row.Entry;
                _checks[row.Entry] = row.Check;
            }

            return table;
        }
    }
}
