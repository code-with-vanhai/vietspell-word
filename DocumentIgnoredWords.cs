using System;
using System.Collections.Generic;
using System.Text;

namespace VietSpell.Probe
{
    internal sealed class DocumentIgnoredWords
    {
        private readonly HashSet<string> words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal event Action Changed;

        internal bool Contains(string text) => words.Count != 0 && words.Contains(text.Normalize(NormalizationForm.FormC));

        internal void Add(string text)
        {
            if (words.Add(text.Normalize(NormalizationForm.FormC))) Changed?.Invoke();
        }
    }
}
