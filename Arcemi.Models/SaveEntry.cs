using System;
using System.IO;

namespace Arcemi.Models
{
    public sealed class SaveEntry<T>
    {
        public SaveEntry(string name, Func<Stream, T> read)
            : this(name, (stream, _) => read(stream))
        {
            ArgumentNullException.ThrowIfNull(read);
        }

        internal SaveEntry(string name, Func<Stream, long, T> read)
        {
            ArgumentException.ThrowIfNullOrEmpty(name);
            ArgumentNullException.ThrowIfNull(read);
            Name = name;
            Read = read;
        }

        public string Name { get; }
        internal Func<Stream, long, T> Read { get; }
    }
}
