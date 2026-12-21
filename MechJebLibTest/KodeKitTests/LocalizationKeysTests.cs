/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>
    /// The text keys of the <c>Localization</c> files. KSP's Localizer keeps the last value of a key defined twice, so the first
    /// text would silently never show.
    /// </summary>
    public class LocalizationKeysTests
    {
        private static readonly Regex _key = new Regex(@"^\s*(#\w+)\s*=", RegexOptions.CultureInvariant);

        private static string Folder([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", "Localization"));

        [Theory]
        [InlineData("en-us")]
        [InlineData("es-es")]
        [InlineData("fr-fr")]
        [InlineData("ru")]
        [InlineData("zh-cn")]
        public void EachKeyIsDefinedOnce(string language)
        {
            string folder = Folder();
            if (!Directory.Exists(folder)) return; // the sources are not next to this build

            // MechJeb's texts and KodeKit's go into the same Localizer
            var first = new Dictionary<string, string>();
            var twice = new List<string>();
            foreach (string file in new[] { language + ".cfg", "KodeKit-" + language + ".cfg" })
            {
                string[] lines = File.ReadAllLines(Path.Combine(folder, file));
                for (int i = 0; i < lines.Length; i++)
                {
                    Match m = _key.Match(lines[i]);
                    if (!m.Success) continue;
                    string key = m.Groups[1].Value, at = $"{file}:{i + 1}";
                    if (first.TryGetValue(key, out string before)) twice.Add($"{key} at {before} and {at}");
                    else first.Add(key, at);
                }
            }

            Assert.NotEmpty(first);
            Assert.True(twice.Count == 0, "keys defined twice (only the last text shows):\n" + string.Join("\n", twice));
        }
    }
}
