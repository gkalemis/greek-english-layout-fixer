using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using OleDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace LayoutFix
{
    internal sealed class SelectionClipboard
    {
        [DllImport("ole32.dll")]
        private static extern int OleGetClipboard(out OleDataObject data);
        [DllImport("ole32.dll")]
        private static extern int OleSetClipboard(OleDataObject data);
        [DllImport("ole32.dll")]
        private static extern int OleIsCurrentClipboard(OleDataObject data);
        [DllImport("ole32.dll")]
        private static extern int OleFlushClipboard();

        private OleDataObject original, temporary;
        private int restoreAfter;

        internal bool Paste(string text, Func<bool> canPaste)
        {
            Restore(true);
            Application.OleRequired();
            if (temporary != null || !canPaste()) return false;
            uint sequence = Native.GetClipboardSequenceNumber();
            if (OleGetClipboard(out original) < 0) return false;

            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, false, text);
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", false, new MemoryStream(new byte[4]));
            temporary = (OleDataObject)data;
            if (Native.GetClipboardSequenceNumber() != sequence || OleSetClipboard(temporary) < 0)
            {
                original = temporary = null;
                return false;
            }

            restoreAfter = unchecked(Environment.TickCount + 400);
            if (canPaste() && Native.Paste()) return true;
            Restore(true);
            return false;
        }

        internal void Restore(bool immediately)
        {
            if (temporary == null || (!immediately && unchecked(Environment.TickCount - restoreAfter) < 0)) return;

            int status = OleIsCurrentClipboard(temporary);
            if (status < 0) return; // A clipboard owner may briefly have it locked.
            if (status == 0)
            {
                if (OleSetClipboard(original) < 0) return;
                if (original != null) OleFlushClipboard();
            }

            original = temporary = null;
        }
    }
}


