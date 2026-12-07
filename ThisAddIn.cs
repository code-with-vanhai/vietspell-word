using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Office = Microsoft.Office.Core;
using Word = Microsoft.Office.Interop.Word;

namespace VietSpell.Probe
{
    public sealed partial class ThisAddIn
    {
        private const string ProbeTitle = "VietSpell";
        private Dictionary<int, WindowResults> windows;
        private List<(Word.Document Document, DocumentIgnoredWords Ignored)> documentSessions;
        private Timer pruneTimer;

        protected override Office.IRibbonExtensibility CreateRibbonExtensibilityObject() => new ProbeRibbon();

        internal void OpenProbe(Word.Window requested)
        {
            try
            {
                string rejection = SpellingResults.ProtectedViewRejection(Application, requested);
                if (rejection != null)
                {
                    MessageBox.Show(rejection, ProbeTitle);
                    return;
                }
                if (requested == null || Application.Windows.Count == 0)
                    return;
                Word.Window active = Application.ActiveWindow;
                int handle = active.Hwnd;
                if (handle == 0 || requested.Hwnd != handle || !ComIdentity.Same(requested, active))
                {
                    MessageBox.Show("Không xác nhận được cửa sổ đã bấm nút. Không đọc tài liệu.", ProbeTitle);
                    return;
                }

                Word.Document document = active.Document;
                if (!SpellingResults.CanRead(document, out rejection))
                {
                    MessageBox.Show(rejection, ProbeTitle);
                    return;
                }

                if (windows == null)
                {
                    windows = new Dictionary<int, WindowResults>();
                    documentSessions = new List<(Word.Document, DocumentIgnoredWords)>();
                    pruneTimer = new Timer { Interval = 100 };
                    pruneTimer.Tick += OnPruneTick;
                    Application.WindowActivate += OnWindowChanged;
                    Application.WindowDeactivate += OnWindowChanged;
                    Application.DocumentBeforeClose += OnDocumentBeforeClose;
                }
                PruneClosedWindows();

                if (!windows.TryGetValue(handle, out WindowResults results))
                {
                    results = new WindowResults(Application, active, document, handle, IgnoreSession(document));
                    try
                    {
                        results.Attach(CustomTaskPanes);
                    }
                    catch (Exception error) when (error is COMException || error is InvalidComObjectException ||
                                                  error is InvalidOperationException)
                    {
                        results.Detach(CustomTaskPanes);
                        throw;
                    }
                    windows.Add(handle, results);
                }
                else if (!results.IsFor(active))
                {
                    // The HWND can be recycled; never route the click through an old pane.
                    MessageBox.Show("Cửa sổ đã thay đổi. Bấm Kiểm tra lại.", ProbeTitle);
                    return;
                }
                results.Scan();
            }
            catch (Exception error) when (error is COMException || error is InvalidComObjectException ||
                                          error is InvalidOperationException)
            {
                Trace.WriteLine($"VietSpell: cannot open scan; HRESULT=0x{error.HResult:X8}");
                MessageBox.Show("Không thể mở bản thử trong cửa sổ Word hiện tại.", ProbeTitle);
            }
        }

        private void OnWindowChanged(Word.Document document, Word.Window window)
        {
            foreach (WindowResults entry in windows.Values)
                entry.DismissPulse();
            // Events can arrive before Word removes the closing window from Application.Windows.
            pruneTimer.Start();
        }

        private void OnPruneTick(object sender, EventArgs e)
        {
            pruneTimer.Stop();
            try
            {
                PruneClosedWindows();
            }
            catch (Exception error) when (error is COMException || error is InvalidComObjectException)
            {
                Trace.WriteLine($"VietSpell: cannot prune closed windows; HRESULT=0x{error.HResult:X8}");
            }
        }

        private void OnDocumentBeforeClose(Word.Document document, ref bool cancel)
        {
            try
            {
                foreach (WindowResults entry in windows.Values)
                    if (entry.IsForDocument(document))
                        entry.InvalidateForClose();
            }
            catch (Exception error) when (error is COMException || error is InvalidComObjectException)
            {
                Trace.WriteLine($"VietSpell: cannot invalidate closing document; HRESULT=0x{error.HResult:X8}");
            }
            // Do not detach here: another handler or the save prompt can cancel the close.
            pruneTimer.Start();
        }

        private DocumentIgnoredWords IgnoreSession(Word.Document document)
        {
            foreach (var session in documentSessions)
                if (ComIdentity.Same(session.Document, document))
                    return session.Ignored;
            var ignored = new DocumentIgnoredWords();
            documentSessions.Add((document, ignored));
            return ignored;
        }

        private void PruneClosedWindows()
        {
            if (documentSessions.Count != 0)
            {
                var open = new List<Word.Document>();
                foreach (Word.Document document in Application.Documents)
                    open.Add(document);
                documentSessions.RemoveAll(session => !open.Exists(document => ComIdentity.Same(session.Document, document)));
            }
            if (windows.Count == 0)
                return;
            var stale = new HashSet<int>(windows.Keys);
            foreach (Word.Window window in Application.Windows)
            {
                int handle = window.Hwnd;
                if (windows.TryGetValue(handle, out WindowResults entry) && entry.IsFor(window))
                    stale.Remove(handle);
            }
            foreach (int handle in stale)
            {
                WindowResults entry = windows[handle];
                windows.Remove(handle);
                entry.Detach(CustomTaskPanes);
            }
        }

        // The VSTO designer calls this hook before OnStartup, including after regeneration.
        private void InternalStartup() => Shutdown += OnProbeShutdown;

        private void OnProbeShutdown(object sender, EventArgs e)
        {
            if (windows == null)
                return;
            pruneTimer.Dispose();
            Application.DocumentBeforeClose -= OnDocumentBeforeClose;
            Application.WindowDeactivate -= OnWindowChanged;
            Application.WindowActivate -= OnWindowChanged;
            // VSTO owns the panes; this event only stops the timer and Word subscriptions.
            windows.Clear();
            documentSessions.Clear();
        }
    }
}
