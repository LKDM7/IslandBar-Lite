using System.IO;

namespace IslandBar;

// Steam peut laisser BytesDownloaded à zéro jusqu’à la pause ou la fin du transfert.
// state_APP_DEPOT.patch indique les blocs reçus. Le manifeste du dépôt donne leur
// taille compressée, contrairement aux fichiers de jeu déjà préalloués sur disque.
internal sealed class SteamChunks
{
    readonly Dictionary<uint, Depot> depots = [];
    internal void Clear() => depots.Clear();

    internal long Downloaded(string root, string library, uint app, long total)
    {
        long bytes = 0;
        if (library == null || total <= 0) return 0;
        var folder = Path.Combine(library, "steamapps", "downloading");
        var prefix = $"state_{app}_";
        try
        {
            if (!Directory.Exists(folder)) return 0;
            foreach (var file in Directory.EnumerateFiles(folder, prefix + "*.patch").Take(64))
            {
                if (!uint.TryParse(Path.GetFileNameWithoutExtension(file).AsSpan(prefix.Length), out var id)) continue;
                try
                {
                    if (!depots.TryGetValue(id, out var depot)) depots[id] = depot = new();
                    bytes += depot.Read(file, root, id);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or FormatException or OverflowException)
                {
                    depots.Remove(id); // fichier remplacé ou incomplet, nouvel essai au prochain relevé
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return bytes <= total ? bytes : 0;
    }

    // Identifiant opaque de 20 octets, sans allocation de chaîne par bloc.
    readonly record struct Block(ulong A, ulong B, uint C)
    {
        public static Block Read(BinaryReader reader) => new(reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt32());
    }

    sealed class Depot
    {
        const int RecordSize = 24;
        ulong manifest;
        long offset, downloaded;
        DateTime created;
        Dictionary<Block, int> sizes;

        public long Read(string path, string root, uint id)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new BinaryReader(file);
            var limit = file.Length;
            if (limit < RecordSize || reader.ReadUInt32() != 0x32344F4D) return 0; // MO42
            file.Position = 8;
            var version = reader.ReadUInt64();
            var creation = File.GetCreationTimeUtc(path);
            if (sizes == null || version != manifest || created != creation || limit < offset)
            {
                var index = Path.Combine(root, "depotcache", $"{id}_{version}.manifest");
                if (!File.Exists(index)) return 0;
                sizes = LoadSizes(index);
                (manifest, created, offset, downloaded) = (version, creation, RecordSize, 0);
            }
            // Seulement les nouveaux enregistrements complets. Un bloc ne compte qu’une fois.
            file.Position = offset;
            while (file.Position + RecordSize <= limit)
            {
                var block = Block.Read(reader);
                var state = reader.ReadUInt32();
                if (state is 0x104 or 0x204 && sizes.Remove(block, out var size)) downloaded += size;
            }
            offset = file.Position;
            return downloaded;
        }
    }

    // ContentManifestPayload : mappings (1) → chunks (6) → sha (1) et cb_compressed (5).
    // https://github.com/SteamDatabase/Protobufs/blob/master/steam/content_manifest.proto
    static Dictionary<Block, int> LoadSizes(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var input = new BinaryReader(file);
        if (input.ReadUInt32() != 0x71F617D0) throw new InvalidDataException();
        int length = input.ReadInt32();
        if (length <= 0 || length > 32 * 1024 * 1024 || length > file.Length - 8) throw new InvalidDataException();
        var payload = new byte[length];
        file.ReadExactly(payload);
        using var buffer = new MemoryStream(payload);
        using var reader = new BinaryReader(buffer);
        Dictionary<Block, int> sizes = [];

        void Parse(int depth, long end)
        {
            Block? block = null;
            int size = 0;
            while (buffer.Position < end)
            {
                int tag = reader.Read7BitEncodedInt();
                switch (tag & 7)
                {
                    case 0:
                        var number = reader.Read7BitEncodedInt64();
                        if (depth == 2 && tag == 40) size = checked((int)number);
                        break;
                    case 1: buffer.Position += 8; break;
                    case 5: buffer.Position += 4; break;
                    case 2:
                        int count = reader.Read7BitEncodedInt();
                        long next = buffer.Position + count;
                        if (count < 0 || next > end) throw new InvalidDataException();
                        if (depth == 0 && tag == 10 || depth == 1 && tag == 50) Parse(depth + 1, next);
                        else if (depth == 2 && tag == 10 && count == 20) block = Block.Read(reader);
                        else buffer.Position = next;
                        break;
                    default: throw new InvalidDataException();
                }
            }
            if (buffer.Position != end) throw new InvalidDataException();
            if (block.HasValue && size > 0) sizes.TryAdd(block.Value, size);
        }
        Parse(0, length);
        return sizes;
    }
}
