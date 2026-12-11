// =============================================================================
// GPAL - Generally Positive Automation Library
// Copyright © 2026 Software Decisions, Inc. All rights reserved.
//
// This file is part of GPAL.
// Licensed under the Apache License, Version 2.0
//
// Primary development, architecture, and vision by Michael B. Vederman,
// CEO of Software Decisions, Inc., Texas.
//
// Internal development maintained privately.
// Public releases appear on GitHub: https://github.com/SoftwareDecisionsInc/GPAL.
//
// See LICENSE for full terms.
// =============================================================================

using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using static GenerallyPositive.Enums;
// The HiddenDesktop property hides the static HiddenDesktop class, so the class is used through this alias.
using Desktops = GenerallyPositive.Browser.HiddenDesktop;

namespace GenerallyPositive.Application
{
    /// <summary>
    /// Keys and mouse clicks on a hidden desktop, which the real keyboard and mouse cannot reach: the messages they
    /// would bring, sent to the program's window from a thread on that desktop, with the keys held set in its
    /// keyboard state. Keys for an open menu are posted, since a menu reads them from its queue.
    /// </summary>
    internal partial class ElementHelper
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT_POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT_RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GUITHREADINFO
        {
            public int Size;
            public int Flags;
            public IntPtr Active;
            public IntPtr Focus;
            public IntPtr Capture;
            public IntPtr MenuOwner;
            public IntPtr MoveSize;
            public IntPtr Caret;
            public INPUT_RECT CaretRect;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetGUIThreadInfo(uint threadId, ref GUITHREADINFO info);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool AttachThreadInput(uint thread, uint toThread, bool attach);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetKeyboardState(byte[] state);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetKeyboardState(byte[] state);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(INPUT_POINT point);

        [DllImport("user32.dll")]
        private static extern bool ScreenToClient(IntPtr window, ref INPUT_POINT point);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint code, uint mapType);

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint threadId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int ToUnicodeEx(uint virtualKey, uint scanCode, byte[] state, StringBuilder text, int size, uint flags, IntPtr layout);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr window, uint flags);

        [DllImport("user32.dll")]
        private static extern uint GetClassLong(IntPtr window, int index);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDlgItem(IntPtr dialog, int id);

        [DllImport("user32.dll")]
        private static extern int GetDlgCtrlID(IntPtr control);

        [DllImport("user32.dll")]
        private static extern IntPtr SetFocus(IntPtr window);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetKeyNameText(int lParam, StringBuilder name, int size);

        private const uint WM_KEYDOWN = 0x0100;
        private const uint WM_KEYUP = 0x0101;
        private const uint WM_CHAR = 0x0102;
        private const uint WM_SYSKEYDOWN = 0x0104;
        private const uint WM_SYSKEYUP = 0x0105;
        private const uint WM_SYSCHAR = 0x0106;
        private const uint WM_MOUSEMOVE = 0x0200;
        private const uint WM_CANCELMODE = 0x001F;
        private const uint WM_GETDLGCODE = 0x0087;
        private const uint WM_NEXTDLGCTL = 0x0028;
        private const uint DM_GETDEFID = 0x0400;

        private const byte VK_LBUTTON = 0x01;
        private const byte VK_RBUTTON = 0x02;
        private const byte VK_MBUTTON = 0x04;
        private const byte VK_TAB = 0x09;
        private const byte VK_RETURN = 0x0D;
        private const byte VK_SHIFT = 0x10;
        private const byte VK_CONTROL = 0x11;
        private const byte VK_MENU = 0x12;
        private const byte VK_ESCAPE = 0x1B;
        private const byte VK_F1 = 0x70;
        private const byte VK_F24 = 0x87;
        private const byte VK_LSHIFT = 0xA0;
        private const byte VK_LCONTROL = 0xA2;
        private const byte VK_LMENU = 0xA4;

        private const int MK_LBUTTON = 0x0001;
        private const int MK_RBUTTON = 0x0002;
        private const int MK_SHIFT = 0x0004;
        private const int MK_CONTROL = 0x0008;
        private const int MK_MBUTTON = 0x0010;

        private const int GUI_INMENUMODE = 0x0004;
        private const int GUI_POPUPMENUMODE = 0x0010;
        private const uint GA_ROOT = 2;
        private const int GCL_STYLE = -26;
        private const uint CS_DBLCLKS = 0x0008;
        private const int DLGC_WANTTAB = 0x0002;
        private const int DLGC_WANTALLKEYS = 0x0004;
        private const int DLGC_DEFPUSHBUTTON = 0x0010;
        private const int DLGC_UNDEFPUSHBUTTON = 0x0020;
        private const int DC_HASDEFID = 0x534B;
        private const int IDOK = 1;
        private const int IDCANCEL = 2;
        private const uint TOUNICODE_KEEP_STATE = 0x0004;

        // how long a key or click is waited for; one whose handler opens a dialog or menu returns only when it closes
        private const uint REPLY_MS = 1_000;

        // the WinForms and WPF windows and keys already warned about, as window:key
        private static readonly System.Collections.Generic.HashSet<string> LoopKeysWarned = new System.Collections.Generic.HashSet<string>();

        /// <summary>
        /// Notes a window and key as warned about.
        /// </summary>
        /// <param name="windowAndKey">The window and key, as window:key</param>
        /// <returns>True the first time</returns>
        private static bool FirstWarning(string windowAndKey)
        {
            bool retVal;

            lock (LoopKeysWarned)
                retVal = LoopKeysWarned.Add(windowAndKey);

            return retVal;
        }

        /// <summary>
        /// Presses one key, holding the modifier keys given: the real keyboard where it reaches, and the key's
        /// messages to the window with the keyboard focus on a hidden desktop.
        /// </summary>
        /// <param name="application">The application the key goes to</param>
        /// <param name="virtualKey">The key</param>
        /// <param name="modifierKeys">Shift, Control and Alt held with it</param>
        internal static void PressKey(Application application, byte virtualKey, ModifierKeys modifierKeys)
        {
            if (true == HardwareReaches(application))
                HardwareHelper.SendKey(virtualKey, modifierKeys);
            else
                KeysOnHiddenDesktop(application, null, virtualKey, modifierKeys | application.HeldKeys);
        }

        /// <summary>
        /// Types text: the real keyboard where it reaches, and each character's messages to the window with the
        /// keyboard focus on a hidden desktop. Keys held by PressModifierKey are held for each character there.
        /// </summary>
        /// <param name="application">The application the text goes to</param>
        /// <param name="text">The text to type</param>
        internal static void TypeText(Application application, string text)
        {
            if (true == HardwareReaches(application))
                HardwareHelper.SendString(text, GPAL.TypingDelay);
            else
                KeysOnHiddenDesktop(application, text ?? string.Empty, 0, application.HeldKeys);
        }

        /// <summary>
        /// Sends keys to the window with the keyboard focus on the application's hidden desktop: the characters of
        /// <paramref name="text"/>, or one key when it is null.
        /// </summary>
        /// <param name="application">The application the keys go to</param>
        /// <param name="text">The text to type, or null for one key</param>
        /// <param name="virtualKey">The one key, when there is no text</param>
        /// <param name="modifierKeys">Shift, Control and Alt held with each key</param>
        private static void KeysOnHiddenDesktop(Application application, string text, byte virtualKey, ModifierKeys modifierKeys)
        {
            IntPtr root = IntPtr.Zero;

            // the window the program was found by; a program not started yet, or whose window has closed, has none
            try
            {
                root = new IntPtr(application.RootAutomationElement?.Current.NativeWindowHandle ?? 0);
            }
            catch (Exception)
            {
            }

            uint rootThread = IntPtr.Zero == root ? 0 : GetWindowThreadProcessId(root, out uint _);

            // Thread 0 would read the focus of the desktop on screen, so with no window nothing is sent.
            if (0 == rootThread)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, "The application has no window, so no keys were sent to it.", application, GPALObjectType.Application);
            else
                Desktops.Launch(application.applicationSettings.HiddenDesktopName, () =>
                {
                    for (int at = 0; at < (null == text ? 1 : text.Length); at++)
                    {
                        // read for each key, since a key can move the focus or open a menu
                        GUITHREADINFO info = new GUITHREADINFO { Size = Marshal.SizeOf(typeof(GUITHREADINFO)) };
                        IntPtr focus = true == GetGUIThreadInfo(rootThread, ref info) && IntPtr.Zero != info.Focus ? info.Focus : root;
                        bool inMenu = 0 != (info.Flags & (GUI_INMENUMODE | GUI_POPUPMENUMODE));
                        short scan = null == text ? (short)virtualKey : HardwareHelper.VkKeyScan(text[at]);

                        if (null != text && 0 < at)
                            Thread.Sleep(HardwareHelper.GetTypingDelay(GPAL.TypingDelay));

                        // A character no key makes, or one typed with nothing held, goes in as itself. A key with
                        // something held goes as the key, the way the keyboard sends it.
                        if (null != text && (-1 == scan || (ModifierKeys.NONE == modifierKeys && ' ' <= text[at] && false == inMenu)))
                            SendMessageTimeout(focus, WM_CHAR, new IntPtr(text[at]), new IntPtr(1), SMTO_NORMAL, REPLY_MS, out IntPtr _);
                        else
                            SendHiddenKey(application, root, focus, inMenu, (byte)(scan & 0xFF), modifierKeys
                                | (null != text && 0 != (scan & 0x100) ? ModifierKeys.Shift : ModifierKeys.NONE)
                                | (null != text && 0 != (scan & 0x200) ? ModifierKeys.Control : ModifierKeys.NONE)
                                | (null != text && 0 != (scan & 0x400) ? ModifierKeys.Alt : ModifierKeys.NONE));
                    }

                    return true;
                });
        }

        /// <summary>
        /// One key, on the hidden desktop's thread: the menu command it is the shortcut for, a dialog's Tab, Enter or
        /// Escape, posted to an open menu, or its messages to the focus.
        /// </summary>
        /// <param name="application">The application the key goes to</param>
        /// <param name="root">The application's window</param>
        /// <param name="focus">The window with the keyboard focus</param>
        /// <param name="inMenu">Whether a menu is open, which reads the keys itself</param>
        /// <param name="virtualKey">The key</param>
        /// <param name="modifierKeys">Shift, Control and Alt held with it</param>
        private static void SendHiddenKey(Application application, IntPtr root, IntPtr focus, bool inMenu, byte virtualKey, ModifierKeys modifierKeys)
        {
            uint thread = GetWindowThreadProcessId(focus, out uint _);
            bool shortcut = false == inMenu && root == GetAncestor(focus, GA_ROOT)
                            && (0 != (modifierKeys & (ModifierKeys.Control | ModifierKeys.Alt)) || (VK_F1 <= virtualKey && VK_F24 >= virtualKey));
            (int Command, bool Greyed, string Name) item = true == shortcut ? ShortcutOnMenu(root, GetMenu(root), virtualKey, modifierKeys) : (0, false, null);

            if (0 != item.Command && true == item.Greyed)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{KeyName(virtualKey, modifierKeys)}] is the shortcut for [{item.Name}], which is greyed out, so its command [{item.Command}] was not sent.", application, GPALObjectType.Application);
            else if (0 != item.Command)
            {
                GPAL.PublishSimpleEvent(GPALEventType.INFO, $"[{KeyName(virtualKey, modifierKeys)}] is the shortcut for [{item.Name}], so command [{item.Command}] was sent to the window it belongs to.", application, GPALObjectType.Application);

                // the high word 1 marks a command from a shortcut, as TranslateAccelerator sends it
                SendMessageTimeout(root, WM_COMMAND, new IntPtr((1 << 16) | (item.Command & 0xFFFF)), IntPtr.Zero, SMTO_NORMAL, REPLY_MS, out IntPtr _);
            }
            // An open menu reads keys from the queue, so they are posted for it to find, and the next key waits until
            // the menu has read this one.
            else if (true == inMenu)
            {
                string menusBefore = MenuState(application);

                PostKeys(focus, virtualKey, 1);
                UntilMenusChange(application, menusBefore);
            }
            else if (false == DialogKey(focus, virtualKey, modifierKeys))
            {
                StringBuilder className = new StringBuilder(64);
                IntPtr window = GetAncestor(focus, GA_ROOT);

                GetClassName(window, className, className.Capacity);

                // WinForms and WPF can act on shortcuts and on Tab, Enter and Escape in their own message loop. Said
                // once for each window and key.
                if ((true == className.ToString().StartsWith("WindowsForms") || true == className.ToString().StartsWith("HwndWrapper"))
                    && (0 != (modifierKeys & (ModifierKeys.Control | ModifierKeys.Alt)) || VK_TAB == virtualKey || VK_RETURN == virtualKey || VK_ESCAPE == virtualKey)
                    && true == FirstWarning($"{window}:{KeyName(virtualKey, modifierKeys)}"))
                    GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{KeyName(virtualKey, modifierKeys)}] went to the control with the focus. [{className}] acts on that key in its own message loop, which a key on a hidden desktop does not pass through, so the program may not act on it.", application, GPALObjectType.Application);

                SendToFocus(focus, thread, virtualKey, modifierKeys);
            }
        }

        /// <summary>
        /// A key's messages to the window with the focus, with the modifiers held while they are handled.
        /// </summary>
        /// <param name="focus">The window with the keyboard focus</param>
        /// <param name="thread">The thread that owns it</param>
        /// <param name="virtualKey">The key</param>
        /// <param name="modifierKeys">Shift, Control and Alt held with it</param>
        private static void SendToFocus(IntPtr focus, uint thread, byte virtualKey, ModifierKeys modifierKeys)
        {
            WithInputHeld(thread, modifierKeys, state =>
                {
                    // Alt without Control is a system key, as the keyboard sends it
                    bool system = 0 != (modifierKeys & ModifierKeys.Alt) && 0 == (modifierKeys & ModifierKeys.Control);
                    StringBuilder typed = new StringBuilder(8);

                    state[virtualKey] = 0x80;
                    SetKeyboardState(state);

                    SendMessageTimeout(focus, true == system ? WM_SYSKEYDOWN : WM_KEYDOWN, new IntPtr(virtualKey), KeyLParam(virtualKey, false, system), SMTO_NORMAL, REPLY_MS, out IntPtr _);

                    // the characters the key makes, which the program's TranslateMessage would send after it
                    int count = ToUnicodeEx(virtualKey, MapVirtualKey(virtualKey, 0), state, typed, typed.Capacity, TOUNICODE_KEEP_STATE, GetKeyboardLayout(thread));

                    for (int at = 0; at < count; at++)
                        SendMessageTimeout(focus, true == system ? WM_SYSCHAR : WM_CHAR, new IntPtr(typed[at]), KeyLParam(virtualKey, false, system), SMTO_NORMAL, REPLY_MS, out IntPtr _);

                    state[virtualKey] = 0;
                    SetKeyboardState(state);

                    SendMessageTimeout(focus, true == system ? WM_SYSKEYUP : WM_KEYUP, new IntPtr(virtualKey), KeyLParam(virtualKey, true, system), SMTO_NORMAL, REPLY_MS, out IntPtr _);
                });
        }

        /// <summary>
        /// A dialog's Tab, Enter and Escape, done the way its message loop does them when the control with the focus
        /// does not take the key: Tab moves the focus, Enter presses the default button or the button with the focus,
        /// and Escape presses Cancel.
        /// </summary>
        /// <param name="focus">The window with the keyboard focus</param>
        /// <param name="virtualKey">The key</param>
        /// <param name="modifierKeys">Shift, Control and Alt held with it</param>
        /// <returns>True when the dialog took the key</returns>
        private static bool DialogKey(IntPtr focus, byte virtualKey, ModifierKeys modifierKeys)
        {
            bool retVal = false;
            IntPtr dialog = GetAncestor(focus, GA_ROOT);
            StringBuilder className = new StringBuilder(64);

            GetClassName(dialog, className, className.Capacity);

            if ("#32770" == className.ToString() && 0 == (modifierKeys & (ModifierKeys.Control | ModifierKeys.Alt))
                && (VK_TAB == virtualKey || VK_RETURN == virtualKey || VK_ESCAPE == virtualKey))
            {
                SendMessageTimeout(focus, WM_GETDLGCODE, new IntPtr(virtualKey), IntPtr.Zero, SMTO_NORMAL, REPLY_MS, out IntPtr reply);

                int code = reply.ToInt32();
                bool pushButton = 0 != (code & (DLGC_DEFPUSHBUTTON | DLGC_UNDEFPUSHBUTTON));

                if (0 == (code & DLGC_WANTALLKEYS) && (VK_TAB != virtualKey || 0 == (code & DLGC_WANTTAB)))
                {
                    if (VK_TAB == virtualKey)
                        SendMessageTimeout(dialog, WM_NEXTDLGCTL, new IntPtr(0 != (modifierKeys & ModifierKeys.Shift) ? 1 : 0), IntPtr.Zero, SMTO_NORMAL, REPLY_MS, out IntPtr _);
                    else
                    {
                        SendMessageTimeout(dialog, DM_GETDEFID, IntPtr.Zero, IntPtr.Zero, SMTO_NORMAL, REPLY_MS, out IntPtr defaultId);

                        int id = VK_ESCAPE == virtualKey ? IDCANCEL
                               : true == pushButton ? GetDlgCtrlID(focus)
                               : DC_HASDEFID == ((defaultId.ToInt32() >> 16) & 0xFFFF) ? defaultId.ToInt32() & 0xFFFF
                               : IDOK;

                        SendMessageTimeout(dialog, WM_COMMAND, new IntPtr(id & 0xFFFF), GetDlgItem(dialog, id), SMTO_NORMAL, REPLY_MS, out IntPtr _);
                    }

                    retVal = true;
                }
            }

            return retVal;
        }

        /// <summary>
        /// Gives the keyboard focus to an element's own window on the application's hidden desktop, from a thread
        /// there joined to the program's input. UIAutomation's SetFocus throws on a hidden desktop.
        /// </summary>
        /// <param name="application">The application the element is in</param>
        /// <param name="element">The element to focus</param>
        /// <returns>True when the element's window has the focus; false when it has no window of its own</returns>
        internal static bool FocusOnHiddenDesktop(Application application, System.Windows.Automation.AutomationElement element)
        {
            bool retVal = false;
            IntPtr window = new IntPtr(element.Current.NativeWindowHandle);

            if (IntPtr.Zero != window)
                Desktops.Launch(application.applicationSettings.HiddenDesktopName, () =>
                {
                    uint thread = GetWindowThreadProcessId(window, out uint _);
                    GUITHREADINFO info = new GUITHREADINFO { Size = Marshal.SizeOf(typeof(GUITHREADINFO)) };

                    WithInputHeld(thread, application.HeldKeys, state => SetFocus(window));

                    retVal = true == GetGUIThreadInfo(thread, ref info) && window == info.Focus;

                    return retVal;
                });

            return retVal;
        }

        /// <summary>
        /// Ends an open menu or a highlighted menu bar on a program's window thread, and waits until it has ended or
        /// <see cref="REPLY_MS"/> passes. Called on a thread on the program's desktop.
        /// </summary>
        /// <param name="thread">The program's window thread</param>
        private static void EndMenuMode(uint thread)
        {
            GUITHREADINFO info = new GUITHREADINFO { Size = Marshal.SizeOf(typeof(GUITHREADINFO)) };

            if (true == GetGUIThreadInfo(thread, ref info) && 0 != (info.Flags & (GUI_INMENUMODE | GUI_POPUPMENUMODE)) && IntPtr.Zero != info.MenuOwner)
            {
                DateTime giveUpAt = DateTime.Now.AddMilliseconds(REPLY_MS);

                SendMessageTimeout(info.MenuOwner, WM_CANCELMODE, IntPtr.Zero, IntPtr.Zero, SMTO_NORMAL, REPLY_MS, out IntPtr _);

                while (true == GetGUIThreadInfo(thread, ref info) && 0 != (info.Flags & (GUI_INMENUMODE | GUI_POPUPMENUMODE)) && DateTime.Now < giveUpAt)
                    Thread.Sleep(10);
            }
        }

        /// <summary>
        /// Ends an open menu or a highlighted menu bar in the application, from a thread on its hidden desktop.
        /// </summary>
        /// <param name="application">The application</param>
        /// <param name="window">A window of the application</param>
        private static void EndMenuModeOf(Application application, IntPtr window)
        {
            Desktops.Launch(application.applicationSettings.HiddenDesktopName, () =>
            {
                EndMenuMode(GetWindowThreadProcessId(window, out uint _));

                return true;
            });
        }

        /// <summary>
        /// Moves to a point, or clicks there: the mouse's messages, sent to the window at the point on the
        /// application's hidden desktop. Keys held by PressModifierKey are held for the click.
        /// </summary>
        /// <param name="application">The application being clicked</param>
        /// <param name="at">The point, in the hidden desktop's screen coordinates</param>
        /// <param name="clickType">Which click; null only moves there</param>
        /// <param name="modifierKeys">Shift, Control and Alt held during the click</param>
        internal static void MouseOnHiddenDesktop(Application application, System.Drawing.Point at, ClickType? clickType, ModifierKeys modifierKeys)
        {
            ModifierKeys held = modifierKeys | application.HeldKeys;

            Desktops.Launch(application.applicationSettings.HiddenDesktopName, () =>
            {
                INPUT_POINT point = new INPUT_POINT { X = at.X, Y = at.Y };
                IntPtr window = WindowFromPoint(point);

                if (IntPtr.Zero != window)
                {
                    uint thread = GetWindowThreadProcessId(window, out uint _);

                    // A click ends an open menu or a highlighted menu bar, as the mouse does when it clicks outside them;
                    // a move does not.
                    if (null != clickType)
                        EndMenuMode(thread);

                    byte button = ClickType.RightClick == clickType ? VK_RBUTTON : ClickType.MiddleClick == clickType ? VK_MBUTTON : VK_LBUTTON;
                    int buttonFlag = VK_RBUTTON == button ? MK_RBUTTON : VK_MBUTTON == button ? MK_MBUTTON : MK_LBUTTON;
                    uint down = VK_RBUTTON == button ? 0x0204u : VK_MBUTTON == button ? 0x0207u : 0x0201u;
                    int keys = (0 != (held & ModifierKeys.Shift) ? MK_SHIFT : 0) | (0 != (held & ModifierKeys.Control) ? MK_CONTROL : 0);

                    ScreenToClient(window, ref point);

                    IntPtr where = new IntPtr((point.Y << 16) | (point.X & 0xFFFF));

                    WithInputHeld(thread, held, state =>
                    {
                        SendMessageTimeout(window, WM_MOUSEMOVE, new IntPtr(keys), where, SMTO_NORMAL, REPLY_MS, out IntPtr _);

                        for (int press = 0; null != clickType && press < (ClickType.LeftDoubleClick == clickType ? 2 : 1); press++)
                        {
                            // The second press of a double click is a double click message, to a window that asks for them.
                            uint pressed = 1 == press && 0 != (GetClassLong(window, GCL_STYLE) & CS_DBLCLKS) ? down + 2 : down;

                            state[button] = 0x80;
                            SetKeyboardState(state);
                            SendMessageTimeout(window, pressed, new IntPtr(keys | buttonFlag), where, SMTO_NORMAL, REPLY_MS, out IntPtr _);

                            state[button] = 0;
                            SetKeyboardState(state);
                            SendMessageTimeout(window, down + 1, new IntPtr(keys), where, SMTO_NORMAL, REPLY_MS, out IntPtr _);
                        }
                    });
                }
                else
                    GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"No window is at [{at.X},{at.Y}] on [{application.applicationSettings.HiddenDesktopName}], so nothing was moved to or clicked.", application, GPALObjectType.Application);

                return true;
            });
        }

        /// <summary>
        /// Joins the keyboard state of a program's window thread and holds the modifier keys for the work, then puts
        /// the state back. Called on a thread on the program's desktop.
        /// </summary>
        /// <param name="thread">The program's window thread</param>
        /// <param name="modifierKeys">Shift, Control and Alt to hold</param>
        /// <param name="work">The messages to send, given the state to change for a key or button</param>
        private static void WithInputHeld(uint thread, ModifierKeys modifierKeys, Action<byte[]> work)
        {
            uint self = GetCurrentThreadId();
            bool attached = AttachThreadInput(self, thread, true);
            byte[] state = new byte[256];
            byte[] was = new byte[256];

            GetKeyboardState(was);
            Array.Copy(was, state, state.Length);

            state[VK_SHIFT] = state[VK_LSHIFT] = (byte)(0 != (modifierKeys & ModifierKeys.Shift) ? 0x80 : 0);
            state[VK_CONTROL] = state[VK_LCONTROL] = (byte)(0 != (modifierKeys & ModifierKeys.Control) ? 0x80 : 0);
            state[VK_MENU] = state[VK_LMENU] = (byte)(0 != (modifierKeys & ModifierKeys.Alt) ? 0x80 : 0);

            SetKeyboardState(state);

            try
            {
                work(state);
            }
            finally
            {
                SetKeyboardState(was);

                if (true == attached)
                    AttachThreadInput(self, thread, false);
            }
        }

        /// <summary>
        /// The lParam of a key message: one press, the key's scan code, the extended key flag, Alt for a system key,
        /// and for a release, that the key was down and is going up.
        /// </summary>
        /// <param name="virtualKey">The key</param>
        /// <param name="up">Whether this is the release</param>
        /// <param name="system">Whether Alt is down</param>
        /// <returns>The lParam</returns>
        private static IntPtr KeyLParam(byte virtualKey, bool up, bool system)
        {
            // the keys the keyboard sends with the extended flag: the arrows and the six above them, the right Control
            // and Alt, Num Lock and the keypad's divide
            bool extended = (0x21 <= virtualKey && 0x28 >= virtualKey) || 0x2D == virtualKey || 0x2E == virtualKey || 0x90 == virtualKey || 0x6F == virtualKey || 0xA3 == virtualKey || 0xA5 == virtualKey;
            uint value = 1u | (MapVirtualKey(virtualKey, 0) << 16) | (true == extended ? 1u << 24 : 0u) | (true == system ? 1u << 29 : 0u) | (true == up ? 0xC0000000u : 0u);

            return new IntPtr(unchecked((int)value));
        }

        /// <summary>
        /// A key and its modifiers as a menu writes them, Ctrl+Alt+S.
        /// </summary>
        /// <param name="virtualKey">The key</param>
        /// <param name="modifierKeys">Shift, Control and Alt held with it</param>
        /// <returns>The key's name</returns>
        private static string KeyName(byte virtualKey, ModifierKeys modifierKeys)
        {
            StringBuilder named = new StringBuilder(32);

            // Windows' own name for the key, from its scan code and extended flag
            GetKeyNameText(KeyLParam(virtualKey, false, false).ToInt32() & 0x01FF0000, named, named.Capacity);

            string key = 0 < named.Length ? named.ToString() : $"key {virtualKey}";

            return (0 != (modifierKeys & ModifierKeys.Control) ? "Ctrl+" : string.Empty)
                 + (0 != (modifierKeys & ModifierKeys.Alt) ? "Alt+" : string.Empty)
                 + (0 != (modifierKeys & ModifierKeys.Shift) ? "Shift+" : string.Empty)
                 + key;
        }
    }
}
