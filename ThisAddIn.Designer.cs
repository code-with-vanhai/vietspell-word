using System;
using Microsoft.Office.Tools;
using Microsoft.Office.Tools.Word;
using Microsoft.VisualStudio.Tools.Applications.Runtime;
using Word = Microsoft.Office.Interop.Word;

namespace VietSpell.Probe
{
    [StartupObject(0)]
    public sealed partial class ThisAddIn : AddInBase
    {
        internal Word.Application Application;
        internal CustomTaskPaneCollection CustomTaskPanes;

        public ThisAddIn(ApplicationFactory factory, IServiceProvider serviceProvider)
            : base(factory, serviceProvider, "AddIn", "ThisAddIn")
        {
            Globals.Factory = factory;
        }

        protected override void Initialize()
        {
            base.Initialize();
            Application = GetHostItem<Word.Application>(typeof(Word.Application), "Application");
            Globals.ThisAddIn = this;
            CustomTaskPanes = Globals.Factory.CreateCustomTaskPaneCollection(
                null, null, "CustomTaskPanes", "CustomTaskPanes", this);
        }

        protected override void FinishInitialization()
        {
            InternalStartup();
            OnStartup();
        }

        protected override void InitializeDataBindings()
        {
            BeginInit();
            CustomTaskPanes.BeginInit();
            CustomTaskPanes.EndInit();
            EndInit();
        }

        protected override void OnShutdown()
        {
            try { CustomTaskPanes.Dispose(); }
            finally { base.OnShutdown(); }
        }
    }

    internal static class Globals
    {
        internal static ApplicationFactory Factory { get; set; }
        internal static ThisAddIn ThisAddIn { get; set; }
    }
}
