using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace LayoutFix
{
    internal static class Native
    {
        internal static readonly UIntPtr InputTag = new UIntPtr(0x4C464958);

        internal delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
        internal delegate void FocusProc(IntPtr hook, uint type, IntPtr window, int objectId,
            int child, uint thread, uint time);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern IntPtr SetWindowsHookEx(int type, HookProc callback, IntPtr instance, uint thread);
        [DllImport("user32.dll")]
        internal static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]
        internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll")]
        internal static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module,
            FocusProc callback, uint process, uint thread, uint flags);
        [DllImport("user32.dll")]
        internal static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")]
        internal static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]
        internal static extern short GetKeyState(int key);
        [DllImport("user32.dll")]
        private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr window, ref ScreenPoint point);
        [DllImport("user32.dll")]
        internal static extern bool SetProcessDPIAware();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int maximum);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, Input[] input, int size);

        [DllImport("user32.dll")]
        private static extern int GetKeyboardLayoutList(int count, [Out] IntPtr[] layouts);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool PostMessage(IntPtr window, uint message, UIntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        internal static extern uint GetClipboardSequenceNumber();

        internal static bool TryLanguage(IntPtr layout, out bool greek)
        {
            long code = layout.ToInt64() & 0xFFFFFFFFL;
            greek = code == 0x04080408 || code == 0x0408;
            return greek || code == 0x04090409 || code == 0x08090809 || code == 0x04090809 ||
                code == 0x0409 || code == 0x0809;
        }

        internal static IntPtr InstalledLayout(bool greek)
        {
            int count = GetKeyboardLayoutList(0, null);
            if (count < 1) return IntPtr.Zero;
            var layouts = new IntPtr[count];
            count = GetKeyboardLayoutList(count, layouts);
            for (int i = 0; i < count; i++)
            {
                bool language;
                if (TryLanguage(layouts[i], out language) && language == greek) return layouts[i];
            }
            return IntPtr.Zero;
        }

        internal static bool RequestLayout(IntPtr focus, IntPtr layout)
        {
            return layout != IntPtr.Zero && PostMessage(focus, 0x50, UIntPtr.Zero, layout);
        }

        internal static bool Paste()
        {
            var inputs = new List<Input>
            {
                new Input(0x11, 0, 0),
                new Input(0x56, 0, 0),
                new Input(0x56, 0, 2),
                new Input(0x11, 0, 2)
            };
            return Send(inputs);
        }

        internal static bool IsDown(int key) { return GetAsyncKeyState(key) < 0; }

        internal static bool TryCaret(IntPtr window, out System.Drawing.Point anchor)
        {
            anchor = System.Drawing.Point.Empty;
            uint process;
            uint thread = GetWindowThreadProcessId(window, out process);
            var info = new GuiThreadInfo { Size = Marshal.SizeOf(typeof(GuiThreadInfo)) };
            if (thread == 0 || !GetGUIThreadInfo(thread, ref info) || info.Caret == IntPtr.Zero ||
                info.Bottom <= info.Top) return false;
            var point = new ScreenPoint { X = info.Right, Y = info.Bottom };
            if (!ClientToScreen(info.Caret, ref point)) return false;
            anchor = new System.Drawing.Point(point.X, point.Y);
            return true;
        }

        internal static bool TryFocus(out IntPtr window, out IntPtr focus)
        {
            window = GetForegroundWindow();
            focus = IntPtr.Zero;
            if (window == IntPtr.Zero) return false;
            uint process;
            uint thread = GetWindowThreadProcessId(window, out process);
            var info = new GuiThreadInfo { Size = Marshal.SizeOf(typeof(GuiThreadInfo)) };
            if (thread == 0 || !GetGUIThreadInfo(thread, ref info) || info.Focus == IntPtr.Zero ||
                (info.Flags & 0x1E) != 0) return false;

            if ((GetWindowLong(info.Focus, -16) & 0x20) != 0)
            {
                var name = new StringBuilder(96);
                GetClassName(info.Focus, name, name.Capacity);
                if (name.ToString().IndexOf("edit", StringComparison.OrdinalIgnoreCase) >= 0)
                    return false;
            }

            focus = info.Focus;
            return true;
        }

        internal static bool Replace(int backspaces, string word, string ending)
        {
            var inputs = new List<Input>();
            for (int i = 0; i < backspaces; i++) AddKey(inputs, 0x08, 0, 0);
            foreach (char character in word) AddKey(inputs, 0, character, 4);
            for (int i = 0; i < ending.Length; i++) AddKey(inputs, 0x20, 0, 0);
            return Send(inputs);
        }

        private static bool Send(List<Input> inputs)
        {
            return SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf(typeof(Input))) == inputs.Count;
        }

        private static void AddKey(List<Input> inputs, ushort key, ushort scan, uint flags)
        {
            inputs.Add(new Input(key, scan, flags));
            inputs.Add(new Input(key, scan, flags | 2));
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct KeyData
        {
            internal uint Key, Scan, Flags, Time;
            internal UIntPtr Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ScreenPoint
        {
            internal int X, Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GuiThreadInfo
        {
            internal int Size;
            internal uint Flags;
            internal IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            internal int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            private readonly uint type;
            private readonly InputData data;

            internal Input(ushort key, ushort scan, uint flags)
            {
                type = 1;
                data = new InputData { Key = new KeyboardInput { Key = key, Scan = scan, Flags = flags, Extra = InputTag } };
            }
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputData
        {
            [FieldOffset(0)] internal KeyboardInput Key;
            [FieldOffset(0)] internal MouseInput Mouse;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        {
            internal ushort Key, Scan;
            internal uint Flags, Time;
            internal UIntPtr Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            internal int X, Y;
            internal uint Data, Flags, Time;
            internal UIntPtr Extra;
        }
    }
}


