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
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;
using static GenerallyPositive.Enums;
// The HiddenDesktop property hides the static HiddenDesktop class, so the class is used through this alias.
using Desktops = GenerallyPositive.Browser.HiddenDesktop;

namespace GenerallyPositive.Application
{
    internal partial class ElementHelper
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetMenu(IntPtr window);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetSubMenu(IntPtr menu, int position);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetMenuItemCount(IntPtr menu);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetMenuItemID(IntPtr menu, int position);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetMenuString(IntPtr menu, int item, System.Text.StringBuilder text, int count, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetParent(IntPtr window);

        [DllImport("user32.dll")]
        private static extern uint GetMenuState(IntPtr menu, uint item, uint flags);

        private const uint MF_BYPOSITION = 0x0400;
        private const uint MF_GRAYED = 0x0001;
        private const uint MF_DISABLED = 0x0002;
        private const int WM_COMMAND = 0x0111;
        private const uint WM_INITMENUPOPUP = 0x0117;

        /// <summary>
        /// The command a Win32 toolbar button sends, and the toolbar it is on. UIAutomation names the button Item N,
        /// where N is the command.
        /// </summary>
        /// <param name="element">The element being clicked</param>
        /// <returns>The command and the toolbar's window; a zero command when the element is not an enabled Win32
        /// toolbar button</returns>
        private static (int Command, IntPtr Toolbar) ToolbarButtonOf(GPALAutomationElement element)
        {
            (int Command, IntPtr Toolbar) retVal = (0, IntPtr.Zero);
            AutomationElement toolbar = null == element.Ae || "Win32" != element.Ae.Current.FrameworkId || false == element.Ae.Current.IsEnabled ? null : TreeWalker.RawViewWalker.GetParent(element.Ae);
            Match item = null == toolbar ? Match.Empty : Regex.Match(element.Ae.Current.AutomationId, @"^Item (\d+)$");

            if (null != toolbar && ControlType.ToolBar == toolbar.Current.ControlType && 0 != toolbar.Current.NativeWindowHandle
                && true == item.Success && true == int.TryParse(item.Groups[1].Value, out int command))
                retVal = (command, new IntPtr(toolbar.Current.NativeWindowHandle));

            return retVal;
        }

        private const int MN_GETHMENU = 0x01E1;
        private const uint MF_SEPARATOR = 0x0800;

        private const uint MF_HILITE = 0x0080;
        private const int WM_SYSCOMMAND = 0x0112;
        private const int SC_KEYMENU = 0xF100;
        private const byte VK_UP = 0x26;
        private const byte VK_RIGHT = 0x27;
        private const byte VK_DOWN = 0x28;

        /// <summary>
        /// The text and Item N number UIAutomation gives a Win32 menu item, read once; its window cannot be asked for
        /// the item's position on a hidden desktop, and an item asked for it reads as gone.
        /// </summary>
        /// <param name="element">The element</param>
        /// <returns>The item's name and its Item N number, zero when it has none; a null name when the element is not
        /// a Win32 menu item</returns>
        private static (string Name, int Item, bool OnMenuBar) Win32MenuItemOf(GPALAutomationElement element)
        {
            (string Name, int Item, bool OnMenuBar) retVal = (null, 0, false);

            try
            {
                if (null != element.Ae && ControlType.MenuItem == element.Ae.Current.ControlType && "Win32" == element.Ae.Current.FrameworkId)
                {
                    Match item = Regex.Match(element.Ae.Current.AutomationId, @"^Item (\d+)$");

                    retVal = (element.Ae.Current.Name.Split('\t')[0].Trim(), true == item.Success ? int.Parse(item.Groups[1].Value) : 0, false);
                }
            }
            catch (ElementNotAvailableException)
            {
            }

            // read on its own: an item on an open menu can fail this and still be found on its menu
            try
            {
                AutomationElement parent = null == retVal.Name ? null : TreeWalker.RawViewWalker.GetParent(element.Ae);

                retVal.OnMenuBar = null != parent && ControlType.MenuBar == parent.Current.ControlType;
            }
            catch (ElementNotAvailableException)
            {
            }

            return retVal;
        }

        /// <summary>
        /// The open Win32 menu an item is on, on the application's hidden desktop, and the Up or Down keys that reach
        /// it from the item highlighted there, or from the top when none is.
        /// </summary>
        /// <param name="application">The application the menu belongs to</param>
        /// <param name="element">The menu item</param>
        /// <returns>The menu's window, zero when the item is on no open menu; the keys, Down when positive and Up when
        /// negative; whether the item is greyed out; whether it opens a submenu; and how many submenus are open below
        /// its menu</returns>
        private static (IntPtr Popup, int Moves, bool Greyed, bool Opens, int Depth) OpenMenuItemOf(Application application, GPALAutomationElement element)
        {
            (IntPtr Popup, int Moves, bool Greyed, bool Opens, int Depth) retVal = (IntPtr.Zero, 0, false, false, 0);
            (string Name, int Item, bool OnMenuBar) menuItem = Win32MenuItemOf(element);
            List<IntPtr> menus = false == string.IsNullOrEmpty(menuItem.Name) && false == menuItem.OnMenuBar ? OpenMenus(application) : new List<IntPtr>();

            // newest first, so a menu's place in the list is how many submenus are open below it
            for (int depth = 0; depth < menus.Count && IntPtr.Zero == retVal.Popup; depth++)
            {
                IntPtr menu = SendMessage(menus[depth], MN_GETHMENU, IntPtr.Zero, IntPtr.Zero);
                int counted = 0;
                int highlighted = -1;

                for (int position = 0; IntPtr.Zero != menu && position < GetMenuItemCount(menu); position++)
                {
                    // for an item that opens a submenu, the high byte is how many items that holds, not flags
                    uint state = GetMenuState(menu, (uint)position, MF_BYPOSITION) & (IntPtr.Zero != GetSubMenu(menu, position) ? 0xFFu : 0xFFFFFFFFu);
                    bool matches = 0 != menuItem.Item && IntPtr.Zero == GetSubMenu(menu, position)
                                 ? menuItem.Item == GetMenuItemID(menu, position)
                                 : string.Equals(MenuItemName(menu, position), menuItem.Name, StringComparison.OrdinalIgnoreCase);

                    // the arrow keys pass over separators
                    if (0 != (state & MF_SEPARATOR))
                        continue;

                    if (0 != (state & MF_HILITE))
                        highlighted = counted;

                    if (true == matches && IntPtr.Zero == retVal.Popup)
                        retVal = (menus[depth], counted, IsGreyed(menu, position), IntPtr.Zero != GetSubMenu(menu, position), depth);

                    counted++;
                }

                // from the highlighted item, or from above the top when none is
                if (menus[depth] == retVal.Popup)
                    retVal.Moves -= highlighted;
            }

            return retVal;
        }

        /// <summary>
        /// The position on the window's menu bar of a Win32 menu bar item, on the application's hidden desktop.
        /// </summary>
        /// <param name="application">The application the menu bar belongs to</param>
        /// <param name="element">The menu bar item</param>
        /// <returns>The window, zero when the element is not on its menu bar; the position; whether it is greyed out;
        /// and whether it opens a menu, which an item that runs a command does not</returns>
        private static (IntPtr Window, int Position, bool Greyed, bool Opens) MenuBarItemOf(Application application, GPALAutomationElement element)
        {
            (IntPtr Window, int Position, bool Greyed, bool Opens) retVal = (IntPtr.Zero, 0, false, false);
            (string Name, int Item, bool OnMenuBar) menuItem = Win32MenuItemOf(element);
            IntPtr root = IntPtr.Zero;

            try
            {
                root = true == menuItem.OnMenuBar ? new IntPtr(application.RootAutomationElement?.Current.NativeWindowHandle ?? 0) : IntPtr.Zero;
            }
            catch (ElementNotAvailableException)
            {
            }

            IntPtr menu = IntPtr.Zero == root ? IntPtr.Zero : GetMenu(root);

            // a menu bar item's Item N is its position, counting from 1
            for (int position = 0; IntPtr.Zero != menu && IntPtr.Zero == retVal.Window && position < GetMenuItemCount(menu); position++)
                if (0 != menuItem.Item ? position + 1 == menuItem.Item : string.Equals(MenuItemName(menu, position), menuItem.Name, StringComparison.OrdinalIgnoreCase))
                    retVal = (root, position, IsGreyed(menu, position), IntPtr.Zero != GetSubMenu(menu, position));

            return retVal;
        }

        /// <summary>
        /// The Win32 menus open on the application's hidden desktop, the newest first.
        /// </summary>
        /// <param name="application">The application</param>
        /// <returns>Their windows</returns>
        private static List<IntPtr> OpenMenus(Application application)
        {
            List<IntPtr> retVal = new List<IntPtr>();

            foreach (IntPtr window in Desktops.WindowsOn(application.applicationSettings.HiddenDesktopName))
            {
                System.Text.StringBuilder className = new System.Text.StringBuilder(16);

                GetClassName(window, className, className.Capacity);

                if ("#32768" == className.ToString())
                    retVal.Add(window);
            }

            return retVal;
        }

        /// <summary>
        /// Posts a key to a window for an open menu to read, as many times as asked.
        /// </summary>
        /// <param name="window">The window</param>
        /// <param name="virtualKey">The key</param>
        /// <param name="times">How many presses</param>
        private static void PostKeys(IntPtr window, byte virtualKey, int times)
        {
            for (int press = 0; press < times; press++)
            {
                PostMessage(window, (int)WM_KEYDOWN, new IntPtr(virtualKey), KeyLParam(virtualKey, false, false));
                PostMessage(window, (int)WM_KEYUP, new IntPtr(virtualKey), KeyLParam(virtualKey, true, false));
            }
        }

        /// <summary>
        /// What the menus on the application's hidden desktop show: how many are open, which item of the newest is
        /// highlighted, and which item of the window's menu bar is highlighted.
        /// </summary>
        /// <param name="application">The application</param>
        /// <returns>As count:position:position; -1 when nothing is highlighted</returns>
        private static string MenuState(Application application)
        {
            List<IntPtr> menus = OpenMenus(application);
            IntPtr root = IntPtr.Zero;

            try
            {
                root = new IntPtr(application.RootAutomationElement?.Current.NativeWindowHandle ?? 0);
            }
            catch (ElementNotAvailableException)
            {
            }

            return $"{menus.Count}:{HighlightedIn(0 < menus.Count ? SendMessage(menus[0], MN_GETHMENU, IntPtr.Zero, IntPtr.Zero) : IntPtr.Zero)}:{HighlightedIn(IntPtr.Zero == root ? IntPtr.Zero : GetMenu(root))}";
        }

        /// <summary>
        /// The highlighted item of a menu.
        /// </summary>
        /// <param name="menu">The menu</param>
        /// <returns>Its position; -1 when none is highlighted</returns>
        private static int HighlightedIn(IntPtr menu)
        {
            int retVal = -1;

            for (int position = 0; IntPtr.Zero != menu && position < GetMenuItemCount(menu); position++)
                if (0 != (GetMenuState(menu, (uint)position, MF_BYPOSITION) & (IntPtr.Zero != GetSubMenu(menu, position) ? 0xFFu : 0xFFFFFFFFu) & MF_HILITE))
                    retVal = position;

            return retVal;
        }

        /// <summary>
        /// Highlights an item on an open menu as the keyboard does: Escape closes each submenu open below its menu,
        /// then Up or Down reaches it. Each key waits until the menu has read it.
        /// </summary>
        /// <param name="application">The application</param>
        /// <param name="popup">The item's menu</param>
        /// <param name="depth">How many submenus are open below it</param>
        /// <param name="moves">Down keys when positive, Up keys when negative</param>
        private static void HighlightOnOpenMenu(Application application, IntPtr popup, int depth, int moves)
        {
            for (int level = 0; level < depth; level++)
            {
                string before = MenuState(application);

                PostKeys(popup, VK_ESCAPE, 1);
                UntilMenusChange(application, before);
            }

            if (0 != moves)
            {
                string before = MenuState(application);

                PostKeys(popup, 0 > moves ? VK_UP : VK_DOWN, Math.Abs(moves));
                UntilMenusChange(application, before);
            }
        }

        /// <summary>
        /// Waits until the menus open on the application's hidden desktop show something other than they did before
        /// keys were posted to them, which is when the menu has read the keys, or <see cref="REPLY_MS"/> passes.
        /// </summary>
        /// <param name="application">The application</param>
        /// <param name="before">What <see cref="MenuState"/> gave before the keys</param>
        private static void UntilMenusChange(Application application, string before)
        {
            DateTime giveUpAt = DateTime.Now.AddMilliseconds(REPLY_MS);

            while (before == MenuState(application) && DateTime.Now < giveUpAt)
                Thread.Sleep(10);
        }

        /// <summary>
        /// The menu items a path asks for, in order, so Window/MenuBar/MenuItem[@Name='File']//MenuItem
        /// [@Name='Save As...'] reads as File then Save As. A step may name its item by @Name or by an @AutomationId
        /// of the form Item N.
        /// </summary>
        /// <param name="selectorPath">The path to read</param>
        /// <returns>Each step's text, with N for an Item N step and 0 for a name; -1 for any other AutomationId, which
        /// no menu item matches</returns>
        private static List<(string Text, int Item)> MenuStepsIn(string selectorPath)
        {
            List<(string Text, int Item)> retVal = new List<(string Text, int Item)>();

            foreach (Match step in Regex.Matches(selectorPath ?? string.Empty, @"MenuItem[^/]*?\[@(Name|AutomationId)='([^']*)'\]"))
            {
                Match item = Regex.Match(step.Groups[2].Value, @"^Item (\d+)$");
                int number = -1;

                if (true == item.Success && false == int.TryParse(item.Groups[1].Value, out number))
                    number = -1;

                retVal.Add((step.Groups[2].Value, "Name" == step.Groups[1].Value ? 0 : number));
            }

            return retVal;
        }

        /// <summary>
        /// Returns a menu item's name without the access-key ampersand and the tab-separated shortcut text.
        /// </summary>
        /// <param name="menu">The menu holding it</param>
        /// <param name="position">Which item</param>
        /// <returns>The item's name</returns>
        private static string MenuItemName(IntPtr menu, int position)
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder(256);

            GetMenuString(menu, position, text, text.Capacity, MF_BYPOSITION);

            string name = text.ToString().Replace("&", string.Empty);
            int shortcut = name.IndexOf('\t');

            return (0 <= shortcut ? name.Substring(0, shortcut) : name).Trim();
        }

        /// <summary>
        /// Whether a menu item is greyed out, which a click or its shortcut does nothing on.
        /// </summary>
        /// <param name="menu">The menu holding it</param>
        /// <param name="position">Which item</param>
        /// <returns>True when it is greyed out</returns>
        private static bool IsGreyed(IntPtr menu, int position)
        {
            return 0 != (GetMenuState(menu, (uint)position, MF_BYPOSITION) & (MF_GRAYED | MF_DISABLED));
        }

        /// <summary>
        /// Returns the command ID for a path of menu items from the window's Win32 menu, and whether the item is greyed
        /// out.
        /// </summary>
        /// <remarks>
        /// A menu opens only by mouse or keyboard, so on a hidden desktop it cannot be walked through UIAutomation.<br/>
        /// An Item N step is the item at position N (counting from 1) when it opens a submenu, and the command with ID N
        /// when it is the last step, which is how UIAutomation names Win32 menu items.<br/>
        /// Each submenu on the path is told it is opening, so the program updates which items are greyed out.
        /// </remarks>
        /// <param name="window">The window the menu belongs to</param>
        /// <param name="menu">The menu to look in</param>
        /// <param name="steps">The items to follow, outermost first</param>
        /// <param name="index">Which of those steps is being looked for</param>
        /// <returns>The command ID of the last item, zero when the path does not lead to one, and whether it is greyed
        /// out</returns>
        private static (int Command, bool Greyed) CommandForMenuPath(IntPtr window, IntPtr menu, List<(string Text, int Item)> steps, int index)
        {
            (int Command, bool Greyed) retVal = (0, false);

            if (IntPtr.Zero != menu && index < steps.Count)
                for (int position = 0; position < GetMenuItemCount(menu) && 0 == retVal.Command; position++)
                {
                    IntPtr inside = GetSubMenu(menu, position);
                    bool last = index == steps.Count - 1;
                    bool matches = 0 == steps[index].Item
                        ? string.Equals(MenuItemName(menu, position), steps[index].Text, StringComparison.OrdinalIgnoreCase)
                        : true == last
                            ? IntPtr.Zero == inside && GetMenuItemID(menu, position) == steps[index].Item
                            : position + 1 == steps[index].Item;

                    if (false == matches)
                        continue;

                    if (true == last && IntPtr.Zero == inside)
                        retVal = (GetMenuItemID(menu, position), IsGreyed(menu, position));
                    else
                    {
                        if (IntPtr.Zero != inside)
                            SendMessageTimeout(window, WM_INITMENUPOPUP, inside, new IntPtr(position), SMTO_NORMAL, REPLY_MS, out IntPtr _);

                        retVal = CommandForMenuPath(window, inside, steps, index + 1);
                    }
                }

            return retVal;
        }

        /// <summary>
        /// The menu item a key is the shortcut for, read from the shortcut text after the item's name, as in
        /// Save As...[tab]Ctrl+Alt+S. Its submenu is told it is opening before the item is read, as TranslateAccelerator
        /// does, so the program updates which of its items are greyed out.
        /// </summary>
        /// <param name="window">The window the menu belongs to</param>
        /// <param name="menu">The menu to look in</param>
        /// <param name="virtualKey">The key</param>
        /// <param name="modifierKeys">Shift, Control and Alt held with it</param>
        /// <returns>The item's command, zero when no item has that shortcut; whether it is greyed out; its name; and
        /// the menu and position it is at</returns>
        private static (int Command, bool Greyed, string Name, IntPtr Menu, int Position) ShortcutIn(IntPtr window, IntPtr menu, byte virtualKey, ModifierKeys modifierKeys)
        {
            (int Command, bool Greyed, string Name, IntPtr Menu, int Position) retVal = (0, false, null, IntPtr.Zero, 0);

            for (int position = 0; IntPtr.Zero != menu && position < GetMenuItemCount(menu) && 0 == retVal.Command; position++)
            {
                IntPtr inside = GetSubMenu(menu, position);

                if (IntPtr.Zero != inside)
                {
                    retVal = ShortcutIn(window, inside, virtualKey, modifierKeys);

                    if (0 != retVal.Command && inside == retVal.Menu)
                    {
                        SendMessageTimeout(window, WM_INITMENUPOPUP, inside, new IntPtr(position), SMTO_NORMAL, REPLY_MS, out IntPtr _);

                        retVal.Greyed = IsGreyed(inside, retVal.Position);
                    }
                }
                else if (true == ShortcutMatches(MenuItemShortcut(menu, position), virtualKey, modifierKeys))
                    retVal = (GetMenuItemID(menu, position), IsGreyed(menu, position), MenuItemName(menu, position), menu, position);
            }

            return retVal;
        }

        /// <summary>
        /// The menu item a key is the shortcut for on a window's menu.
        /// </summary>
        /// <param name="window">The window the menu belongs to</param>
        /// <param name="menu">The window's menu</param>
        /// <param name="virtualKey">The key</param>
        /// <param name="modifierKeys">Shift, Control and Alt held with it</param>
        /// <returns>The item's command, zero when no item has that shortcut; whether it is greyed out; and its name</returns>
        private static (int Command, bool Greyed, string Name) ShortcutOnMenu(IntPtr window, IntPtr menu, byte virtualKey, ModifierKeys modifierKeys)
        {
            (int Command, bool Greyed, string Name, IntPtr Menu, int Position) found = ShortcutIn(window, menu, virtualKey, modifierKeys);

            return (found.Command, found.Greyed, found.Name);
        }

        /// <summary>
        /// The shortcut a menu item shows after its name, the text after the tab.
        /// </summary>
        /// <param name="menu">The menu holding it</param>
        /// <param name="position">Which item</param>
        /// <returns>The shortcut, empty when the item shows none</returns>
        private static string MenuItemShortcut(IntPtr menu, int position)
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder(256);

            GetMenuString(menu, position, text, text.Capacity, MF_BYPOSITION);

            int tab = text.ToString().LastIndexOf('\t');

            return 0 <= tab ? text.ToString().Substring(tab + 1).Trim() : string.Empty;
        }

        /// <summary>
        /// Whether a menu's shortcut text names a key and its modifiers: Ctrl, Alt and Shift joined to the key by +,
        /// as in Ctrl+Alt+S, F5 or Ctrl++.
        /// </summary>
        /// <param name="shortcut">The shortcut text</param>
        /// <param name="virtualKey">The key</param>
        /// <param name="modifierKeys">Shift, Control and Alt held with it</param>
        /// <returns>True when the shortcut is that key with exactly those modifiers</returns>
        private static bool ShortcutMatches(string shortcut, byte virtualKey, ModifierKeys modifierKeys)
        {
            bool retVal = false;
            Match parts = Regex.Match(shortcut, @"^((?:(?:Ctrl|Control|Alt|Shift)\s*\+\s*)*)(.+)$", RegexOptions.IgnoreCase);

            if (true == parts.Success)
            {
                string named = parts.Groups[1].Value.ToUpperInvariant();
                ModifierKeys modifiers = (true == named.Contains("CTRL") || true == named.Contains("CONTROL") ? ModifierKeys.Control : ModifierKeys.NONE)
                                       | (true == named.Contains("ALT") ? ModifierKeys.Alt : ModifierKeys.NONE)
                                       | (true == named.Contains("SHIFT") ? ModifierKeys.Shift : ModifierKeys.NONE);

                retVal = modifiers == (modifierKeys & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift))
                         && virtualKey == KeyNamed(parts.Groups[2].Value.Trim());
            }

            return retVal;
        }

        /// <summary>
        /// The key a menu's shortcut text names: a letter, digit or sign, F1 to F24, or a key's name such as Del or
        /// PgUp.
        /// </summary>
        /// <param name="name">The key's part of the shortcut text</param>
        /// <returns>The key, zero when the name is not one of these</returns>
        private static int KeyNamed(string name)
        {
            int retVal = 0;
            Match function = Regex.Match(name, @"^F(\d{1,2})$", RegexOptions.IgnoreCase);

            if (1 == name.Length && -1 != HardwareHelper.VkKeyScan(name[0]))
                retVal = HardwareHelper.VkKeyScan(name[0]) & 0xFF;
            else if (true == function.Success && 1 <= int.Parse(function.Groups[1].Value) && 24 >= int.Parse(function.Groups[1].Value))
                retVal = 0x6F + int.Parse(function.Groups[1].Value);
            else
                switch (name.Replace(" ", string.Empty).ToUpperInvariant())
                {
                    case "BKSP": case "BACKSPACE": retVal = 0x08; break;
                    case "TAB": retVal = 0x09; break;
                    case "ENTER": case "RETURN": retVal = 0x0D; break;
                    case "ESC": case "ESCAPE": retVal = 0x1B; break;
                    case "SPACE": retVal = 0x20; break;
                    case "PGUP": case "PAGEUP": retVal = 0x21; break;
                    case "PGDN": case "PAGEDOWN": retVal = 0x22; break;
                    case "END": retVal = 0x23; break;
                    case "HOME": retVal = 0x24; break;
                    case "LEFT": retVal = 0x25; break;
                    case "UP": retVal = 0x26; break;
                    case "RIGHT": retVal = 0x27; break;
                    case "DOWN": retVal = 0x28; break;
                    case "INS": case "INSERT": retVal = 0x2D; break;
                    case "DEL": case "DELETE": retVal = 0x2E; break;
                }

            return retVal;
        }

        /// <summary>
        /// A menu item found through the window's menu, for a path UIAutomation could not walk.
        /// </summary>
        /// <param name="application">The application being searched</param>
        /// <param name="selectorPath">The path that found nothing</param>
        /// <returns>An element carrying the command that item sends, null when the path names no such item</returns>
        private static GPALAutomationElement MenuItemFor(Application application, string selectorPath)
        {
            GPALAutomationElement retVal = null;
            List<(string Text, int Item)> steps = MenuStepsIn(selectorPath);
            AutomationElement root = application.RootAutomationElement;

            if (0 < steps.Count && null != root)
            {
                IntPtr window = new IntPtr(root.Current.NativeWindowHandle);
                (int Command, bool Greyed) item = CommandForMenuPath(window, GetMenu(window), steps, 0);

                if (0 != item.Command)
                {
                    GPAL.PublishSimpleEvent(GPALEventType.DEBUG, $"[{string.Join(" then ", steps.ConvertAll(step => step.Text))}] was not there to be walked, so it was read from the window's own menu, where it sends command [{item.Command}].", application, GPALObjectType.Application);

                    retVal = new GPALAutomationElement { MenuCommand = item.Command, MenuWindow = window, MenuGreyed = item.Greyed };
                }
            }

            return retVal;
        }

        /// <summary>
        /// Expands a collapsed menu item (e.g. a submenu), trying ExpandCollapsePattern, then InvokePattern,
        /// then a hardware click fallback at a random point within the element. If <see cref="GPAL.SimulateMouse"/>
        /// or the current selector requests it, moves and clicks the hardware mouse over the element instead.
        /// </summary>
        /// <param name="application">The Application the element belongs to</param>
        /// <param name="automationElement">The menu item element to expand</param>
        public static void ExpandMenuItem(Application application, AutomationElement automationElement)
        {
            // the real mouse where it reaches; on a hidden desktop, the patterns below
            if ((true == GPAL.SimulateMouse || true == application.CurrentUOW.CurrentSelector?.SimulateMouse) && true == HardwareReaches(application))
            {
                HardwareHelper.MoveMouse((int)automationElement.Current.BoundingRectangle.X, (int)automationElement.Current.BoundingRectangle.Y, 10, 10);    // up to 10 pixels of random offset on each axis
                HardwareHelper.LeftClick((int)automationElement.Current.BoundingRectangle.X, (int)automationElement.Current.BoundingRectangle.Y);
                Thread.Sleep(250); // wait for display before trying to find elements
            }
            else
            {
                // read before the patterns are tried; invoking a menu item can remove it, and a removed element throws
                string control = string.Empty;
                System.Windows.Rect bounds = System.Windows.Rect.Empty;

                try
                {
                    control = automationElement.Current.LocalizedControlType;
                    bounds = automationElement.Current.BoundingRectangle;

                    ExpandCollapsePattern pattern = automationElement.GetCurrentPattern(ExpandCollapsePattern.Pattern) as ExpandCollapsePattern;
                    pattern.Expand();
                }
                catch (Exception)
                {
                    try
                    {
                        InvokePattern pattern = automationElement.GetCurrentPattern(InvokePattern.Pattern) as InvokePattern;
                        pattern.Invoke();
                    }
                    catch (Exception)
                    {
                        // A menu with neither pattern only opens with the mouse, if at all. Give up quietly; the Win32
                        // menu is searched next.
                        if (false == HardwareReaches(application))
                            GPAL.PublishSimpleEvent(GPALEventType.DEBUG, "A menu would not open through UIAutomation and the mouse cannot open it either, so what is on it is read from the window's own menu.", application, GPALObjectType.Application);
                        else
                        {
                            GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"Unable to expand menuitem for Control [{control}], using hardware fallback.", application, GPALObjectType.Application);

                            Random random = new Random(10007);

                            // an item too small for a random point, or gone, is aimed at its middle (both offsets 0)
                            bool roomy = 4 <= bounds.Width && 4 <= bounds.Height;
                            int offsetX = true == roomy ? random.Next(1, (int)bounds.Width - 2) : 0;
                            int offsetY = true == roomy ? random.Next(1, (int)bounds.Height - 2) : 0;
                            ElementHelper.HardwareClick(application, new GPALAutomationElement(automationElement), Enums.ClickType.LeftClick, Enums.ModifierKeys.NONE, offsetX, offsetY);
                        }
                    }
                }
            }
        }
    }
}
