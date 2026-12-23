using System;
using System.IO;

namespace Arcemi.Models
{
    public sealed record LocalizationCacheInfo(string Path, long? SizeBytes, DateTime? UpdatedUtc,
        int? LocalizedNameCount, bool LoadedFromCache, TimeSpan LoadDuration, string Warning)
    {
        internal static LocalizationCacheInfo Inspect(string path, int? count, bool hit, TimeSpan duration, string warning)
        {
            var file = path == null ? null : new FileInfo(path);
            return new LocalizationCacheInfo(path, file?.Exists == true ? file.Length : null,
                file?.Exists == true ? file.LastWriteTimeUtc : null, count, hit, duration, warning);
        }
    }
}
