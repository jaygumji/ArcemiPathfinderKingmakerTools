using System;
using System.Buffers.Binary;
using System.IO;

namespace Arcemi.Models.Warhammer40KDarkHeresy
{
    internal sealed class W40KDHHealthStat : IGameUnitStatsEntry
    {
        private readonly float _original;
        private readonly int? _offset;
        private readonly int _originalPercent;
        private int _saved;
        private int _value;

        public W40KDHHealthStat(float missing, int? offset)
        {
            _original = missing;
            _offset = offset;
            // Keep the endpoints distinct so a slightly damaged unit can be healed fully.
            _originalPercent = missing <= 0 ? 100 : missing >= 1 ? 0
                : Math.Clamp((int)Math.Round((1d - missing) * 100), 1, 99);
            _saved = _value = _originalPercent;
        }

        public string Name => "Health %";
        public string Info => "Approximate HP";
        public bool IsReadOnly => !_offset.HasValue || _original is < 0 or > 1 || !float.IsFinite(_original);
        public int? Minimum => 0;
        public int? Maximum => 100;
        public bool HasChanged => _saved != _value;
        public float Missing => _value == _originalPercent ? _original : (100 - _value) / 100f;

        public int Value
        {
            get => _value;
            set {
                if (!TrySetValue(value)) {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }
            }
        }

        public bool TrySetValue(int value)
        {
            if (IsReadOnly || value is < 0 or > 100) {
                return false;
            }
            _value = value;
            return true;
        }

        public void WriteTo(byte[] bytes)
        {
            if (_value == _originalPercent) {
                return;
            }
            Span<byte> field = bytes.AsSpan(_offset.Value, sizeof(float));
            if (BinaryPrimitives.ReadSingleLittleEndian(field) != _original) {
                throw new InvalidDataException("The saved health fraction changed unexpectedly.");
            }
            BinaryPrimitives.WriteSingleLittleEndian(field, Missing);
        }

        public void AcceptChanges() => _saved = _value;
    }
}
