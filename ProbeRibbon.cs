using System.Runtime.InteropServices;
using Office = Microsoft.Office.Core;
using Word = Microsoft.Office.Interop.Word;

namespace VietSpell.Probe
{
    [ComVisible(true)]
    public sealed class ProbeRibbon : Office.IRibbonExtensibility
    {
        public string GetCustomUI(string ribbonId) => ribbonId == "Microsoft.Word.Document" ?
            @"<customUI xmlns='http://schemas.microsoft.com/office/2009/07/customui'>
                <ribbon><tabs><tab id='VietSpellProbe' label='VietSpell'>
                  <group id='VietSpellScan' label='Bản thử'>
                    <button id='VietSpellLoad' label='Kiểm tra' size='large' imageMso='SpellingAndGrammar'
                            screentip='Kiểm tra chính tả tiếng Việt' supertip='Dò lỗi nghi chính tả trong DOCX hoặc tài liệu Word mới, không sửa tài liệu.'
                            onAction='OnScan'/>
                  </group>
                </tab></tabs></ribbon>
              </customUI>" : null;

        public void OnScan(Office.IRibbonControl control)
        {
            object context = control.Context;
            Globals.ThisAddIn.OpenProbe(context as Word.Window);
        }
    }
}
