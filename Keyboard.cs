using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace LayoutFix
{
    internal sealed class Keyboard : IDisposable
    {
        private readonly Lexicon lexicon;
        private readonly Native.HookProc keyboardProc;
        private readonly Native.HookProc mouseProc;
        private readonly Native.FocusProc focusProc;
        private readonly Thread focusThread;
        private readonly System.Windows.Forms.Timer timer;
        private readonly SelectionClipboard clipboard = new SelectionClipboard();
        private readonly TypingToken token = new TypingToken();
        private LanguageBadge badge;
        private string badgeField;
        private IntPtr badgeLayout, observedLayout;
        private int layoutObservedAt;
        private volatile LanguageNotice languageNotice;
        private IntPtr keyboardHook, mouseHook, focusHook, currentLayout;
        private volatile bool disposed;
        private volatile FocusSnapshot approvedFocus;
        private volatile Options options;
        private SelectionRequest queuedSelection;
        private volatile SelectionResult preparedSelection;
        private int focusChanges, inputChanges;
        private string currentField;
        private Edit lastEdit;
        private bool quotedCode;
        private volatile bool enabled = true;
        private bool preferencesDirty;
        private Action pendingMapping;
        internal string LastDecision { get; private set; }

        internal Keyboard(Lexicon lexicon, Options options)
        {
            LastDecision = "Δεν υπάρχει ακόμη απόφαση διόρθωσης.";
            this.lexicon = lexicon;
            this.options = options;
            keyboardProc = OnKey;
            mouseProc = OnMouse;
            focusProc = OnFocus;
            keyboardHook = Native.SetWindowsHookEx(13, keyboardProc, Native.GetModuleHandle(null), 0);
            mouseHook = Native.SetWindowsHookEx(14, mouseProc, Native.GetModuleHandle(null), 0);
            focusHook = Native.SetWinEventHook(0x8005, 0x8005, IntPtr.Zero, focusProc, 0, 0, 0);
            if (keyboardHook == IntPtr.Zero || mouseHook == IntPtr.Zero || focusHook == IntPtr.Zero)
            {
                Dispose();
                throw new InvalidOperationException("Δεν ήταν δυνατή η παρακολούθηση της εισόδου των Windows.");
            }
            timer = new System.Windows.Forms.Timer { Interval = 45 };
            timer.Tick += (sender, args) =>
            {
                clipboard.Restore(false);
                ApplySelection();
                ApplyLanguageNotice();
                SavePreferences();
                var show = pendingMapping;
                if (show != null && !Native.IsDown(0x78) && !Native.IsDown(0x11))
                {
                    pendingMapping = null;
                    show();
                }
            };
            timer.Start();
            focusThread = new Thread(WatchFocus) { IsBackground = true, Name = "LayoutFix focus" };
            focusThread.Start();
        }

        internal bool Enabled
        {
            get { return enabled; }
            set { enabled = value; InvalidateFocus(); }
        }

        internal void SetOptions(Options value)
        {
            options = value;
            InvalidateFocus();
        }

        private void WatchFocus()
        {
            while (!disposed)
            {
                try
                {
                    RefreshFocus();
                    ObserveLayout();
                    SelectionRequest request = Interlocked.Exchange(ref queuedSelection, null);
                    if (request != null) ReadSelection(request);
                }
                catch (Exception)
                {
                    approvedFocus = null;
                }
                Thread.Sleep(45);
            }
        }

        private void RefreshFocus()
        {
            int generation = Volatile.Read(ref focusChanges);
            IntPtr window, nativeFocus;
            if (!enabled || !Native.TryFocus(out window, out nativeFocus))
            {
                approvedFocus = null;
                return;
            }

            Options settings = options;
            CorrectionMode mode = settings.HasRules ? settings.ForProcess(ProcessName(window)) : CorrectionMode.Automatic;
            if (mode == CorrectionMode.Disabled)
            {
                if (generation == Volatile.Read(ref focusChanges))
                    approvedFocus = new FocusSnapshot(window, nativeFocus, generation, "disabled", mode);
                return;
            }

            string id = TextFocus.Identify(window, nativeFocus);
            if (generation == Volatile.Read(ref focusChanges))
                approvedFocus = id == null ? null : new FocusSnapshot(window, nativeFocus, generation, id, mode);
        }

        private static string ProcessName(IntPtr window)
        {
            uint process;
            Native.GetWindowThreadProcessId(window, out process);
            try
            {
                using (Process app = Process.GetProcessById((int)process)) return app.ProcessName;
            }
            catch (Exception ex)
            {
                if (ex is ArgumentException || ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception)
                    return null;
                throw;
            }
        }

        private void ObserveLayout()
        {
            FocusSnapshot focus = approvedFocus;
            IntPtr layout;
            bool greek;
            if (!options.ShowLanguage || focus == null || focus.Mode == CorrectionMode.Disabled ||
                !TryCurrentLayout(focus, out layout) || !Native.TryLanguage(layout, out greek))
                return;

            if (layout != observedLayout)
            {
                layoutObservedAt = observedLayout == IntPtr.Zero ? 0 : Environment.TickCount;
                observedLayout = layout;
            }
            if (layoutObservedAt == 0) return;
            if (unchecked(Environment.TickCount - layoutObservedAt) > 500)
            {
                layoutObservedAt = 0;
                return;
            }

            try
            {
                System.Drawing.Point caret;
                if (!TextFocus.TryCaret(focus.Window, focus.NativeFocus, out caret)) return;
                languageNotice = new LanguageNotice(focus.Identity, layout, greek, caret);
                layoutObservedAt = 0;
            }
            catch (Exception)
            {
                // Providers can drop the caret while their focused editor changes.
            }
        }

        private void ApplyLanguageNotice()
        {
            if (languageNotice == null && (badge == null || !badge.Visible)) return;
            FocusSnapshot focus = approvedFocus;
            IntPtr current;
            if (!options.ShowLanguage || !TryCurrentLayout(focus, out current))
            {
                if (badge != null && badge.Visible) badge.Dismiss();
                languageNotice = null;
                return;
            }
            if (badge != null && badge.Visible && (badgeField != focus.Identity || badgeLayout != current))
                badge.Dismiss();

            LanguageNotice notice = languageNotice;
            languageNotice = null;
            if (notice == null || notice.Field != focus.Identity || notice.Layout != current ||
                unchecked(Environment.TickCount - notice.Time) > 350) return;

            if (badge == null) badge = new LanguageBadge();
            badgeField = notice.Field;
            badgeLayout = notice.Layout;
            badge.Display(notice.Caret, notice.FromGreek);
        }

        private IntPtr OnKey(int code, IntPtr message, IntPtr data)
        {
            if (code >= 0 && enabled && (message.ToInt64() == 0x100 || message.ToInt64() == 0x104))
            {
                var key = (Native.KeyData)Marshal.PtrToStructure(data, typeof(Native.KeyData));
                if (key.Extra != Native.InputTag)
                {
                    Interlocked.Increment(ref inputChanges);
                    if ((key.Flags & 0x10) != 0) Reset(true);
                }
                if ((key.Flags & 0x10) == 0)
                {
                    try
                    {
                        if (HandleKey((int)key.Key)) return new IntPtr(1);
                    }
                    catch (Exception)
                    {
                        Reset(true);
                    }
                }
            }
            return Native.CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        private bool HandleKey(int key)
        {
            FocusSnapshot focus = approvedFocus;
            IntPtr layout;
            bool greek = false;
            string unavailable = null;
            if (!TryCurrentLayout(focus, out layout))
                unavailable = "Το ενεργό πεδίο επεξεργασίας δεν αναγνωρίστηκε.";
            else if (focus.Mode == CorrectionMode.Disabled)
                unavailable = "Η διόρθωση είναι ανενεργή για αυτήν την εφαρμογή.";
            else if (!Native.TryLanguage(layout, out greek))
                unavailable = "Η ενεργή διάταξη πληκτρολογίου δεν υποστηρίζεται.";
            if (unavailable != null)
            {
                if (key == 0x20 || key == 0x78) LastDecision = unavailable;
                Reset(false);
                currentField = null;
                return false;
            }

            if (focus.Identity != currentField)
            {
                Reset(false);
                quotedCode = false;
                currentField = focus.Identity;
            }
            else if (currentLayout != layout)
            {
                token.Clear(false);
                if (lastEdit != null && lastEdit.SwitchedTo != layout) lastEdit = null;
            }
            currentLayout = layout;

            if (key == 0x10 || key == 0xA0 || key == 0xA1 || key == 0x14) return false;
            bool shift = Native.IsDown(0x10);
            bool control = Native.IsDown(0x11);
            bool altOrWindows = Native.IsDown(0x12) || Native.IsDown(0x5B) || Native.IsDown(0x5C);

            // Preserve the token while Ctrl is pressed, until the shortcut is known.
            if (key == 0x11 || key == 0xA2 || key == 0xA3) return false;
            if (key == 0x78 && control && !shift && !altOrWindows)
            {
                if (pendingMapping != null) return true;
                var candidate = token.Current ?? token.Previous;
                string keys = lastEdit != null ? lastEdit.Keys : candidate == null ? null : candidate.Keys;
                bool sourceGreek = lastEdit != null ? lastEdit.FromGreek : greek;
                if (quotedCode || !Lexicon.IsKeySequence(keys) || Lexicon.Render(keys, sourceGreek) == null)
                {
                    LastDecision = "Δεν υπάρχει διαθέσιμη λέξη για το Ctrl+F9.";
                    return false;
                }
                Reset(false);
                pendingMapping = () =>
                {
                    IntPtr current;
                    var active = approvedFocus;
                    if (!enabled || !TryCurrentLayout(active, out current) || active.Identity != focus.Identity) return;
                    Enabled = false;
                    try
                    {
                        using (var dialog = new MappingForm(lexicon, keys, sourceGreek))
                            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                                LastDecision = "Ενημερώθηκαν οι προσωπικές αντιστοιχίσεις.";
                    }
                    finally { Enabled = true; }
                };
                return true;
            }

            if (key == 0x77 && control && shift && !altOrWindows)
            {
                Reset(true);
                var request = new SelectionRequest(focus, layout, greek, Volatile.Read(ref inputChanges));
                Interlocked.Exchange(ref queuedSelection, request);
                return true;
            }

            if (control || altOrWindows)
            {
                Reset(true);
                return false;
            }

            if (key == 0x79 && !shift && lastEdit != null)
            {
                Edit edit = lastEdit;
                Reset(false);
                if (!Native.Replace(edit.Replacement.Length + edit.Ending.Length, edit.Original, edit.Ending))
                    return false;
                if (edit.SwitchedTo != IntPtr.Zero) Native.RequestLayout(focus.NativeFocus, edit.Layout);
                Remember(edit.Keys, edit.FromGreek, false);
                LastDecision = "Έγινε αναίρεση και αποθηκεύτηκε προσωπική εξαίρεση.";
                return true;
            }

            bool justCorrected = lastEdit != null;
            lastEdit = null;
            if (key == 0x20 || key == 0x78)
            {
                bool manual = key == 0x78;
                WordCandidate word = token.Current ?? (manual ? token.Previous : null);
                if (token.Blocked && !justCorrected) LastDecision = "Το τμήμα προστατεύτηκε ως πιθανή διεύθυνση, αρχείο ή κώδικας, ή περιέχει μη υποστηριζόμενα πλήκτρα.";
                else if (word == null && manual) LastDecision = "Δεν υπάρχει διαθέσιμη προηγούμενη λέξη για το F9.";
                bool corrected = !shift && word != null && CorrectWord(focus, layout, greek, word, manual, manual ? "" : " ", "");
                if (!manual && !corrected)
                {
                    if (shift) token.Clear(false);
                    else token.FinishSpace();
                }
                return corrected;
            }

            if (key == 0x0D)
            {
                Reset(false);
                return false;
            }

            if (key == 0x09)
            {
                InvalidateFocus();
                return false;
            }

            if (key == 0xC0 && !greek && !shift)
            {
                quotedCode = !quotedCode;
                token.Clear(true);
            }
            else if (!shift && key == 0xBC)
            {
                WordCandidate word = token.Current;
                if (word != null && word.Punctuation.Length == 0 && CorrectWord(focus, layout, greek, word, false, "", ","))
                    return true;
                token.EndWith(',');
            }
            else if (!shift && key == 0xBE)
            {
                token.EndWith('.');
            }
            else if (shift && (key == 0x31 || (!greek && key == 0xBF)))
            {
                token.EndWith(key == 0x31 ? '!' : '?');
            }
            else if (key >= 'A' && key <= 'Z' && (!greek || key != 'Q'))
            {
                bool upper = shift ^ ((Native.GetKeyState(0x14) & 1) != 0);
                token.Append(upper ? (char)key : (char)(key + ('a' - 'A')));
            }
            else if (key == 0xBA && !shift)
            {
                token.Append(';');
            }
            else
            {
                token.Clear(true);
            }
            return false;
        }

        private bool CorrectWord(FocusSnapshot focus, IntPtr layout, bool greek, WordCandidate word, bool manual,
            string ending, string newPunctuation)
        {
            if (!manual && focus.Mode != CorrectionMode.Automatic)
            {
                LastDecision = "Η εφαρμογή είναι σε λειτουργία «Μόνο χειροκίνητα».";
                return false;
            }
            if (!manual && (word.Punctuation.Contains("!") || word.Punctuation.Contains("?")))
            {
                LastDecision = "Μετά από θαυμαστικό ή ερωτηματικό η λέξη διορθώνεται με F9.";
                return false;
            }

            string sequence = word.Keys;
            string original = Lexicon.Render(sequence, greek);
            if (!manual && (quotedCode || (TypingToken.LooksLikeIdentifier(sequence) && lexicon.Mapping(sequence, greek) == null)))
            {
                LastDecision = "Η αυτόματη διόρθωση παρέλειψε πιθανό κώδικα ή αναγνωριστικό.";
                return false;
            }
            string reason = "Το F9 δεν βρήκε μετατροπή για τη λέξη.";
            string replacement = original == null || !Lexicon.IsKeySequence(sequence) ? null : manual ? lexicon.Convert(sequence, greek) :
                lexicon.Suggest(sequence, greek, out reason);
            if (replacement == null || replacement == original)
            {
                LastDecision = reason;
                return false;
            }

            string punctuation = word.Punctuation + newPunctuation;
            ending = new string(' ', word.Spaces) + ending;
            if (!Native.Replace(original.Length + word.Punctuation.Length + word.Spaces, replacement + punctuation, ending))
            {
                LastDecision = "Τα Windows δεν επιβεβαίωσαν την εισαγωγή της διόρθωσης.";
                return false;
            }
            Reset(manual || newPunctuation.Length > 0);
            bool targetGreek = !greek;
            if (lexicon.Mapping(sequence, greek) != null)
                targetGreek = replacement[0] >= 'Ά' && replacement[0] <= 'ώ';
            IntPtr switched = targetGreek == greek ? IntPtr.Zero : SwitchLayout(focus, layout, targetGreek);
            lastEdit = new Edit(sequence, greek, original + punctuation, replacement + punctuation, ending, layout, switched);
            LastDecision = manual ? "Έγινε χειροκίνητη διόρθωση με F9." : "Έγινε αυτόματη διόρθωση.";
            if (manual) Remember(sequence, greek, true);
            return true;
        }

        private bool TryCurrentLayout(FocusSnapshot focus, out IntPtr layout)
        {
            layout = IntPtr.Zero;
            IntPtr window, nativeFocus;
            if (focus == null || focus.Generation != Volatile.Read(ref focusChanges) ||
                unchecked(Environment.TickCount - focus.Observed) > 400 ||
                !Native.TryFocus(out window, out nativeFocus) || window != focus.Window || nativeFocus != focus.NativeFocus)
                return false;

            uint process;
            uint thread = Native.GetWindowThreadProcessId(window, out process);
            if (thread == 0) return false;
            layout = Native.GetKeyboardLayout(thread);
            return layout != IntPtr.Zero;
        }

        private IntPtr SwitchLayout(FocusSnapshot focus, IntPtr layout, bool greek)
        {
            IntPtr current;
            bool currentGreek;
            if (!options.SwitchLayout || !TryCurrentLayout(focus, out current) || current != layout ||
                !Native.TryLanguage(current, out currentGreek) || currentGreek == greek)
                return IntPtr.Zero;

            IntPtr target = Native.InstalledLayout(greek);
            return Native.RequestLayout(focus.NativeFocus, target) ? target : IntPtr.Zero;
        }

        private bool SelectionIsCurrent(SelectionRequest request)
        {
            IntPtr layout;
            FocusSnapshot focus = approvedFocus;
            return enabled && request.Input == Volatile.Read(ref inputChanges) &&
                unchecked(Environment.TickCount - request.Started) < 1500 &&
                focus != null && focus.Identity == request.Focus.Identity &&
                TryCurrentLayout(focus, out layout) && layout == request.Layout;
        }

        private void ReadSelection(SelectionRequest request)
        {
            if (!SelectionIsCurrent(request)) return;
            string selected = TextFocus.ReadSelection(request.Focus.Window, request.Focus.NativeFocus);
            if (selected == null || !SelectionIsCurrent(request)) return;
            bool fromGreek = Lexicon.SelectionFromGreek(selected, request.FromGreek);
            string converted = lexicon.ConvertSelection(selected, fromGreek);
            if (converted != selected) preparedSelection = new SelectionResult(request, converted, fromGreek);
        }

        private void ApplySelection()
        {
            SelectionResult result = preparedSelection;
            if (result == null) return;
            SelectionRequest request = result.Request;
            if (!SelectionIsCurrent(request))
            {
                preparedSelection = null;
                return;
            }
            if (Native.IsDown(0x11) || Native.IsDown(0x10) || Native.IsDown(0x12)) return;
            preparedSelection = null;

            bool multiline = result.Text.IndexOfAny(new[] { '\r', '\n', '\t' }) >= 0;
            bool applied = multiline ? clipboard.Paste(result.Text, () => SelectionIsCurrent(request)) :
                Native.Replace(0, result.Text, "");
            if (applied) SwitchLayout(approvedFocus, request.Layout, !result.FromGreek);
        }

        private IntPtr OnMouse(int code, IntPtr message, IntPtr data)
        {
            long kind = message.ToInt64();
            if (code >= 0 && (kind == 0x201 || kind == 0x204 || kind == 0x207 ||
                kind == 0x20A || kind == 0x20B || kind == 0x20E))
                InvalidateFocus();

            return Native.CallNextHookEx(IntPtr.Zero, code, message, data);
        }

        private void OnFocus(IntPtr hook, uint type, IntPtr window, int objectId, int child,
            uint thread, uint time)
        {
            InvalidateFocus();
        }

        private void InvalidateFocus()
        {
            Interlocked.Increment(ref focusChanges);
            approvedFocus = null;
            currentField = null;
            Reset(false);
        }

        private void Reset(bool block)
        {
            token.Clear(block);
            lastEdit = null;
        }

        private void Remember(string sequence, bool greek, bool allow)
        {
            lexicon.Remember(sequence, greek, allow);
            preferencesDirty = true;
        }

        private void SavePreferences()
        {
            if (!preferencesDirty) return;
            preferencesDirty = false;
            try { lexicon.Save(); }
            catch (Exception ex)
            {
                System.Windows.Forms.MessageBox.Show(
                    "Δεν αποθηκεύτηκε η προτίμηση.\n" + ex.Message, "LayoutFix");
            }
        }

        public void Dispose()
        {
            disposed = true;
            if (keyboardHook != IntPtr.Zero) Native.UnhookWindowsHookEx(keyboardHook);
            if (mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(mouseHook);
            if (focusHook != IntPtr.Zero) Native.UnhookWinEvent(focusHook);
            if (timer != null)
            {
                timer.Dispose();
                clipboard.Restore(true);
                SavePreferences();
            }
            if (badge != null) badge.Dispose();
        }

        private sealed class LanguageNotice
        {
            internal readonly string Field;
            internal readonly IntPtr Layout;
            internal readonly bool FromGreek;
            internal readonly System.Drawing.Point Caret;
            internal readonly int Time = Environment.TickCount;

            internal LanguageNotice(string field, IntPtr layout, bool greek, System.Drawing.Point caret)
            {
                Field = field;
                Layout = layout;
                FromGreek = greek;
                Caret = caret;
            }
        }

        private sealed class FocusSnapshot
        {
            internal readonly IntPtr Window, NativeFocus;
            internal readonly int Generation, Observed;
            internal readonly string Identity;
            internal readonly CorrectionMode Mode;

            internal FocusSnapshot(IntPtr window, IntPtr nativeFocus, int generation, string id, CorrectionMode mode)
            {
                Window = window;
                NativeFocus = nativeFocus;
                Generation = generation;
                Observed = Environment.TickCount;
                Identity = window + "/" + nativeFocus + "/" + generation + "/" + id;
                Mode = mode;
            }
        }

        private sealed class SelectionRequest
        {
            internal readonly FocusSnapshot Focus;
            internal readonly IntPtr Layout;
            internal readonly bool FromGreek;
            internal readonly int Input, Started;

            internal SelectionRequest(FocusSnapshot focus, IntPtr layout, bool fromGreek, int input)
            {
                Focus = focus;
                Layout = layout;
                FromGreek = fromGreek;
                Input = input;
                Started = Environment.TickCount;
            }
        }

        private sealed class SelectionResult
        {
            internal readonly SelectionRequest Request;
            internal readonly string Text;
            internal readonly bool FromGreek;

            internal SelectionResult(SelectionRequest request, string text, bool fromGreek)
            {
                Request = request;
                Text = text;
                FromGreek = fromGreek;
            }
        }

        private sealed class Edit
        {
            internal readonly string Keys, Original, Replacement, Ending;
            internal readonly bool FromGreek;
            internal readonly IntPtr Layout, SwitchedTo;

            internal Edit(string keys, bool fromGreek, string original, string replacement, string ending,
                IntPtr layout, IntPtr switchedTo)
            {
                Keys = keys;
                FromGreek = fromGreek;
                Original = original;
                Replacement = replacement;
                Ending = ending;
                Layout = layout;
                SwitchedTo = switchedTo;
            }
        }
    }
}

