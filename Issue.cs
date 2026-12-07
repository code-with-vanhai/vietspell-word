namespace VietSpell.Probe
{
    internal sealed class Issue
    {
        internal Issue(int start, int end, string text, string suggestion, string context, bool inTable,
            IssueSnippet snippet, FindingChannel channel = FindingChannel.Spelling, bool isHint = false, string note = null)
        {
            Start = start;
            End = end;
            Text = text;
            Suggestion = suggestion;
            Context = context;
            InTable = inTable;
            Snippet = snippet;
            Channel = channel;
            IsHint = isHint;
            Note = note;
        }

        internal int Start { get; }
        internal int End { get; }
        internal string Text { get; }
        internal string Suggestion { get; }
        internal string Context { get; }
        internal bool InTable { get; }
        internal IssueSnippet Snippet { get; }
        internal FindingChannel Channel { get; }
        internal bool IsHint { get; }
        internal string Note { get; }
    }
}
