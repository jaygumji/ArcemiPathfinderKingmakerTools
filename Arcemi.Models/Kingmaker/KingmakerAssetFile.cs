using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Arcemi.Models.Kingmaker
{
    // Unity 2018 serialized file v17. Kingmaker strips the type tree. Only MonoScript
    // and MonoBehaviour objects are needed, so skip textures, audio and meshes.
    internal sealed class KingmakerAssetFile : IDisposable
    {
        private readonly FileStream _stream;
        private byte[] _buffer = new byte[128 * 1024];
        private readonly long _fileSize;
        private long _start = -1;
        private int _length;
        internal readonly record struct Asset(long Id, long Offset, int Size);

        internal KingmakerAssetFile(string path)
        {
            _stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            _fileSize = _stream.Length;
        }

        public void Dispose() => _stream.Dispose();

        internal List<Asset> Objects(int classId)
        {
            Span<byte> header = stackalloc byte[20];
            _stream.ReadExactly(header);
            int size = BinaryPrimitives.ReadInt32BigEndian(header);
            int start = BinaryPrimitives.ReadInt32BigEndian(header[12..]);
            if (BinaryPrimitives.ReadInt32BigEndian(header[8..]) != 17 || header[16] != 0
                || start > _fileSize || size < 12 || size > 64 * 1024 * 1024 || size > start - header.Length) {
                throw new InvalidDataException("Unsupported Kingmaker Unity asset header.");
            }
            byte[] metadata = new byte[size];
            _stream.ReadExactly(metadata);
            var reader = new Fields(metadata);
            int versionLength = metadata.AsSpan().IndexOf((byte)0);
            if (versionLength < 0 || !metadata.AsSpan().StartsWith("2018."u8)) {
                throw new InvalidDataException("Unknown Kingmaker Unity version.");
            }
            reader.Skip(versionLength + 5);
            if (reader.Take(1)[0] != 0) {
                throw new InvalidDataException("Expected a stripped Unity type tree.");
            }
            int[] classes = new int[reader.Count(23)];
            for (int i = 0; i < classes.Length; i++) {
                classes[i] = reader.Int();
                reader.Skip(classes[i] == 114 ? 35 : 19);
            }
            int count = reader.Count(20);
            reader.Align();
            var objects = new List<Asset>();
            for (int i = 0; i < count; i++) {
                long id = reader.Long();
                long offset = start + (long)reader.Int();
                int length = reader.Int();
                int type = reader.Int();
                if ((uint)type >= classes.Length || offset < start || length < 0 || offset + length > _fileSize) {
                    throw new InvalidDataException("Invalid Kingmaker Unity object table.");
                }
                if (classes[type] == classId) {
                    objects.Add(new Asset(id, offset, length));
                }
            }
            objects.Sort((a, b) => a.Offset.CompareTo(b.Offset));
            return objects;
        }

        // The returned span is valid until the next object read.
        internal ReadOnlySpan<byte> Read(Asset asset)
        {
            if (asset.Size > 32 * 1024 * 1024) {
                throw new InvalidDataException("Unexpected Kingmaker object size.");
            }
            if (_start < 0 || asset.Offset < _start || asset.Offset + asset.Size > _start + _length) {
                if (asset.Size > _buffer.Length) {
                    _buffer = new byte[asset.Size];
                }
                _start = _stream.Position = asset.Offset;
                _length = (int)Math.Min(_buffer.Length, _fileSize - _start);
                _stream.ReadExactly(_buffer.AsSpan(0, _length));
            }
            return _buffer.AsSpan((int)(asset.Offset - _start), asset.Size);
        }

        internal ref struct Fields(ReadOnlySpan<byte> bytes)
        {
            private ReadOnlySpan<byte> _remaining = bytes;
            private int _position;
            internal ReadOnlySpan<byte> Remaining => _remaining;

            internal ReadOnlySpan<byte> Take(int size)
            {
                if ((uint)size > _remaining.Length) {
                    throw new InvalidDataException("Truncated Kingmaker Unity field.");
                }
                var span = _remaining[..size];
                _remaining = _remaining[size..];
                _position += size;
                return span;
            }

            internal void Skip(int size) => Take(size);
            internal void Align() => Skip((-_position) & 3);
            internal int Int() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
            internal long Long() => BinaryPrimitives.ReadInt64LittleEndian(Take(8));
            internal int Count(int stride)
            {
                int count = Int();
                if ((uint)count > _remaining.Length / stride) {
                    throw new InvalidDataException("Invalid Kingmaker Unity array length.");
                }
                return count;
            }

            internal string Text()
            {
                string text = Encoding.UTF8.GetString(Take(Int()));
                Align();
                return text;
            }

            internal long Reference(int file = 0)
            {
                int index = Int();
                long id = Long();
                return index == file ? id : 0;
            }
        }
    }
}
