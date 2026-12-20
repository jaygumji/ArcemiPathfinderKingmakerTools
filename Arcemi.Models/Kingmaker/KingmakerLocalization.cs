using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Arcemi.Models.Kingmaker
{
    internal static class KingmakerLocalization
    {
        private static readonly Regex Markup = new(@"\{/?(?:g|n|d)(?:\|[^}]*)?\}|</?(?:b|i|color|size)(?:=[^>]*)?>", RegexOptions.Compiled);

        internal static Dictionary<string, string> Load(FileInfo[] files, out bool complete)
        {
            complete = true;
            var strings = new Dictionary<string, string>();
            foreach (FileInfo file in files) {
                try {
                    using var stream = file.OpenRead();
                    using var document = JsonDocument.Parse(stream);
                    foreach (var item in document.RootElement.GetProperty("strings").EnumerateArray()) {
                        string text = item.GetProperty("Value").GetString();
                        if (!string.IsNullOrWhiteSpace(text)) {
                            strings[item.GetProperty("Key").GetString() ?? throw new JsonException()] = Markup.Replace(text, "").Trim();
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException) {
                    complete = false;
                    Logger.Current.Warning($"Skipping Kingmaker localization file {file}. {ex.Message}");
                }
            }
            return strings;
        }
    }
}
