using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;

namespace VietSpell.Probe
{
    internal sealed class UserRulesStore
    {
        internal const int Limit = 500;
        private const string Header = "# Từ sai<TAB>Từ đúng<TAB>Ghi chú. Để trống Từ đúng để chỉ nhắc.";
        private List<string> lines = new List<string>();
        private readonly List<PhraseRule> rules = new List<PhraseRule>();
        private readonly List<int> indices = new List<int>();
        private (DateTime Stamp, long Length) version;
        private bool loaded;

        internal UserRulesStore(string path = null) { Path = path ?? VietSpellFiles.PathFor("user-rules.tsv"); }
        internal string Path { get; }
        internal bool Error { get; private set; }
        internal int InvalidCount { get; private set; }
        internal IReadOnlyList<PhraseRule> Rules => rules;
        internal PhraseRules MatchRules { get; private set; }

        internal void Reload()
        {
            try
            {
                var current = Version();
                if (loaded && current == version) return;
                var updated = new List<string>();
                if (current.Length >= 0)
                {
                    using (var reader = VietSpellFiles.OpenText(Path))
                        for (string line; (line = reader.ReadLine()) != null;)
                            updated.Add(line);
                    if (Version() != current) throw new IOException("The rules file changed during reading.");
                }
                Apply(updated, current);
            }
            catch (Exception error) when (VietSpellFiles.IsFileError(error))
            {
                loaded = false;
                Error = true;
                rules.Clear();
                indices.Clear();
                InvalidCount = 0;
                MatchRules = null;
            }
        }

        internal bool Save(int index, PhraseRule rule)
        {
            if (!loaded || index < -1 || index >= rules.Count || (index < 0 && (rule == null || rules.Count == Limit)))
                return false;
            if (rule != null)
            {
                if (!PhraseRule.TryCreate(rule.Wrong, rule.Suggestion, index >= 0 ? rules[index].Note : rule.Note, out rule))
                    return false;
                for (int i = 0; i < rules.Count; ++i)
                    if (i != index && string.Equals(rules[i].Wrong, rule.Wrong, StringComparison.OrdinalIgnoreCase))
                        return false;
            }
            var updated = new List<string>(lines);
            if (rule == null) updated.RemoveAt(indices[index]);
            else
            {
                string row = rule.Wrong + "\t" + rule.Suggestion + "\t" + rule.Note;
                if (index < 0)
                {
                    if (version.Length < 0) updated.Add(Header);
                    updated.Add(row);
                }
                else updated[indices[index]] = row;
            }
            try
            {
                if (Version() != version) return false;
                if (version.Length >= 0)
                {
                    if ((File.GetAttributes(Path) & FileAttributes.ReadOnly) != 0) return false;
                    // Detect exclusive editor locks before attempting replacement.
                    using (File.Open(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { }
                }
                var saved = VietSpellFiles.Write(Path, updated, version.Length >= 0);
                Apply(updated, saved);
                return true;
            }
            catch (Exception error) when (VietSpellFiles.IsFileError(error)) { return false; }
        }

        internal void EnsureFile()
        {
            if (Version().Length >= 0) return;
            var initial = new List<string> { Header };
            var saved = VietSpellFiles.Write(Path, initial, false);
            if (loaded && version.Length < 0) Apply(initial, saved);
        }

        private (DateTime Stamp, long Length) Version()
        {
            try
            {
                var file = new FileInfo(Path);
                long length = file.Length;
                return (file.LastWriteTimeUtc, length);
            }
            catch (FileNotFoundException)
            {
                if (Directory.Exists(Path)) throw new IOException("The rules path is a directory.");
                return (default(DateTime), -1);
            }
            catch (DirectoryNotFoundException) { return (default(DateTime), -1); }
        }

        private void Apply(List<string> updated, (DateTime Stamp, long Length) current)
        {
            lines = updated;
            version = current;
            rules.Clear();
            indices.Clear();
            InvalidCount = 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Count; ++i)
            {
                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("#", StringComparison.Ordinal)) continue;
                if (rules.Count == Limit || !PhraseRule.TryParse(line, out PhraseRule rule) || !seen.Add(rule.Wrong))
                {
                    ++InvalidCount;
                    continue;
                }
                rules.Add(rule);
                indices.Add(i);
            }
            MatchRules = rules.Count == 0 ? null : new PhraseRules(rules);
            loaded = true;
            Error = false;
        }
    }

    internal static class VietSpellFiles
    {
        internal static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        internal static string PathFor(string name) => System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VietSpell", name);

        internal static StreamReader OpenText(string path) => new StreamReader(path, new UTF8Encoding(true, true), false);

        internal static bool IsFileError(Exception error) => error is IOException || error is UnauthorizedAccessException ||
            error is SecurityException || error is DecoderFallbackException || error is EncoderFallbackException;

        internal static (DateTime Stamp, long Length) Write(string path, IEnumerable<string> lines, bool replace)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllLines(temporary, lines, Utf8);
                var info = new FileInfo(temporary);
                var version = (info.LastWriteTimeUtc, info.Length);
                if (replace) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                return version;
            }
            finally
            {
                try { File.Delete(temporary); }
                catch (Exception error) when (IsFileError(error)) { }
            }
        }
    }
}
