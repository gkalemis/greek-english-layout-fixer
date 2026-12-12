using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using Accessibility;

namespace LayoutFix
{
    internal static class TextFocus
    {
        private const uint ClientObject = 0xFFFFFFFC;
        private const int AccessibleText = 0x2A;
        private const int Focused = 0x4;
        private const int UnavailableOrReadOnlyOrProtected = 0x1 | 0x40 | 0x20000000;

        private static readonly Guid Accessible2Id = new Guid("E89F726E-C4F4-4C19-BB19-B647D7FA8478");

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"),
            InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface AccessibilityServiceProvider
        {
            [PreserveSig]
            int QueryService(ref Guid service, ref Guid iid, out IntPtr result);
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetAccessible2State(IntPtr instance, out int state);

        [DllImport("oleacc.dll")]
        private static extern int AccessibleObjectFromWindow(IntPtr window, uint objectId,
            ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IAccessible accessible);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int maximum);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, UIntPtr wParam,
            IntPtr lParam, uint flags, uint timeout, out UIntPtr result);

        internal static string Identify(IntPtr window, IntPtr nativeFocus)
        {
            // Accessibility is used only for control metadata. Do not query text, content or values.
            if (IsNativeEdit(nativeFocus)) return "win32";

            try
            {
                AutomationElement field = AutomationElement.FocusedElement;
                if (field != null && BelongsToWindow(field, window, nativeFocus))
                {
                    if (Equals(field.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty), true) ||
                        !field.Current.IsEnabled) return null;

                    if (field.Current.HasKeyboardFocus)
                    {
                        bool? writable = IsWritable(field);
                        if (writable.HasValue)
                            return writable.Value ? "uia/" + String.Join(".", field.GetRuntimeId()) : null;
                    }
                }
            }
            catch (Exception ex)
            {
                if (!(ex is ElementNotAvailableException || ex is COMException ||
                    ex is InvalidOperationException || ex is UnauthorizedAccessException)) throw;
                // Older providers can expose their focused control through MSAA only.
            }

            return IdentifyAccessibleEdit(nativeFocus) ??
                (nativeFocus == window ? null : IdentifyAccessibleEdit(window));
        }

        internal const int MaximumSelection = 12000;

        internal static bool TryCaret(IntPtr window, IntPtr nativeFocus, out System.Drawing.Point anchor)
        {
            if (Native.TryCaret(window, out anchor)) return true;
            AutomationElement field = AutomationElement.FocusedElement;
            if (field == null || !field.Current.HasKeyboardFocus || !BelongsToWindow(field, window, nativeFocus))
                return false;

            object pattern;
            if (!field.TryGetCurrentPattern(TextPattern.Pattern, out pattern)) return false;
            TextPatternRange[] ranges = ((TextPattern)pattern).GetSelection();
            if (ranges == null || ranges.Length != 1) return false;
            TextPatternRange range = ranges[0].Clone();
            if (range.CompareEndpoints(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End) != 0)
                return false;
            bool after = range.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, 1) == 1;
            if (!after && range.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -1) != -1)
            {
                var editor = field.Current.BoundingRectangle;
                if (field.Current.ControlType != ControlType.Edit || editor.IsEmpty || editor.Height < 12)
                    return false;
                anchor = new System.Drawing.Point((int)editor.Left + 6, (int)editor.Top + 16);
                return true;
            }
            var rectangles = range.GetBoundingRectangles();
            if (rectangles.Length == 0 || rectangles[0].IsEmpty || rectangles[0].Height <= 0) return false;
            var rect = rectangles[0];
            anchor = new System.Drawing.Point((int)(after ? rect.Left : rect.Right), (int)rect.Bottom);
            return true;
        }

        internal static string ReadSelection(IntPtr window, IntPtr nativeFocus)
        {
            AutomationElement field = AutomationElement.FocusedElement;
            if (field == null || !BelongsToWindow(field, window, nativeFocus) ||
                !field.Current.HasKeyboardFocus || !field.Current.IsEnabled ||
                Equals(field.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty), true) ||
                IsWritable(field) != true) return null;

            object pattern;
            if (!field.TryGetCurrentPattern(TextPattern.Pattern, out pattern)) return null;
            var text = (TextPattern)pattern;
            if (text.SupportedTextSelection == SupportedTextSelection.None) return null;
            TextPatternRange[] ranges = text.GetSelection();
            if (ranges == null || ranges.Length != 1 ||
                Equals(ranges[0].GetAttributeValue(TextPattern.IsReadOnlyAttribute), true)) return null;

            string selected = ranges[0].GetText(MaximumSelection + 1);
            if (String.IsNullOrEmpty(selected) || selected.Length > MaximumSelection ||
                selected.IndexOfAny(new[] { '\uFFFC', '\0' }) >= 0) return null;
            return selected;
        }

        private static bool IsNativeEdit(IntPtr window)
        {
            var name = new StringBuilder(64);
            GetClassName(window, name, name.Capacity);
            string type = name.ToString();
            if (!type.Equals("Edit", StringComparison.OrdinalIgnoreCase) &&
                !type.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) &&
                !type.StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase)) return false;

            const int passwordOrReadOnly = 0x20 | 0x800;
            if ((GetWindowLong(window, -16) & passwordOrReadOnly) != 0 || !IsWindowEnabled(window)) return false;

            UIntPtr character;
            return SendMessageTimeout(window, 0xD2, UIntPtr.Zero, IntPtr.Zero, 0x2, 70, out character) != IntPtr.Zero &&
                character == UIntPtr.Zero;
        }

        private static bool? IsWritable(AutomationElement field)
        {
            ControlType type = field.Current.ControlType;
            object pattern;
            if (type == ControlType.Edit)
            {
                if (field.TryGetCurrentPattern(ValuePattern.Pattern, out pattern))
                    return !((ValuePattern)pattern).Current.IsReadOnly;
                if (!field.TryGetCurrentPattern(TextPattern.Pattern, out pattern))
                    return null;
                return !Equals(((TextPattern)pattern).DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute), true);
            }

            if (type != ControlType.Document && type != ControlType.Custom &&
                type != ControlType.Pane && type != ControlType.Group) return null;
            if (!field.TryGetCurrentPattern(TextPattern.Pattern, out pattern)) return null;

            var text = (TextPattern)pattern;
            object readOnly = text.DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute);
            if (readOnly is bool) return !(bool)readOnly;

            if (text.SupportedTextSelection != SupportedTextSelection.None)
            {
                foreach (TextPatternRange selection in text.GetSelection())
                    if (Equals(selection.GetAttributeValue(TextPattern.IsReadOnlyAttribute), false)) return true;
            }

            // Some document providers support text ranges without publishing the read-only attribute.
            // A custom surface needs positive evidence that it is editable.
            return type == ControlType.Document ? (bool?)true : null;
        }

        private static bool BelongsToWindow(AutomationElement field, IntPtr window, IntPtr nativeFocus)
        {
            uint process;
            Native.GetWindowThreadProcessId(window, out process);
            if (process != 0 && field.Current.ProcessId == process) return true;

            AutomationElement parent = field;
            for (int level = 0; level < 32 && parent != null; level++)
            {
                int handle = parent.Current.NativeWindowHandle;
                if (handle != 0 && (handle == window.ToInt64() || handle == nativeFocus.ToInt64()))
                    return true;
                parent = TreeWalker.RawViewWalker.GetParent(parent);
            }
            return false;
        }

        private static string IdentifyAccessibleEdit(IntPtr window)
        {
            IAccessible accessible;
            Guid iid = typeof(IAccessible).GUID;
            if (AccessibleObjectFromWindow(window, ClientObject, ref iid, out accessible) != 0 || accessible == null)
                return null;

            for (int depth = 0; depth < 16; depth++)
            {
                object active = accessible.accFocus;
                var child = active as IAccessible;
                if (child != null)
                {
                    accessible = child;
                    continue;
                }

                int id = active is int ? (int)active : 0;
                object state = accessible.get_accState(id);
                if (!(state is int) ||
                    ((int)state & (Focused | UnavailableOrReadOnlyOrProtected)) != Focused)
                    return null;

                object role = accessible.get_accRole(id);
                if (role is int && (int)role == AccessibleText)
                    return "msaa/" + window + "/" + depth + "/" + id;

                // Some editable regions have a generic role in MSAA and advertise editability in IA2.
                IAccessible target = id == 0 ? accessible : accessible.get_accChild(id) as IAccessible;
                return IsAccessible2Editable(target) ? "ia2/" + window + "/" + depth + "/" + id : null;
            }
            return null;
        }
        private static bool IsAccessible2Editable(IAccessible target)
        {
            var provider = target as AccessibilityServiceProvider;
            if (provider == null) return false;

            Guid service = typeof(IAccessible).GUID;
            Guid iid = Accessible2Id;
            IntPtr pointer;
            if (provider.QueryService(ref service, ref iid, out pointer) != 0 || pointer == IntPtr.Zero)
                return false;
            try
            {
                const int statesSlot = 7 + 21 + 7; // IDispatch, IAccessible, preceding IAccessible2 methods.
                IntPtr vtable = Marshal.ReadIntPtr(pointer);
                IntPtr method = Marshal.ReadIntPtr(vtable, statesSlot * IntPtr.Size);
                var getStates = (GetAccessible2State)Marshal.GetDelegateForFunctionPointer(
                    method, typeof(GetAccessible2State));
                int state;
                const int editable = 0x8;
                const int invalid = 0x4 | 0x4000; // Defunct or stale.
                return getStates(pointer, out state) == 0 && (state & (editable | invalid)) == editable;
            }
            finally
            {
                Marshal.Release(pointer);
            }
        }
    }
}





