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
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GenerallyPositive.GPALForm
{
    /// <summary>
    /// The Windows folder dialog: the one with the Select Folder button, which takes the folder selected in it or,
    /// with nothing selected, the folder it is showing.
    /// </summary>
    internal static class FolderPicker
    {
        const uint pickFolders = 0x20;
        const uint fileSystemOnly = 0x40;
        const uint fileSystemPath = 0x80058000;

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        class FileOpenDialog
        {
        }

        // IModalWindow's Show, then IFileDialog's methods in the order Windows declares them, as far as GetResult
        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint count, IntPtr types);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem folder);
            void SetFolder(IShellItem folder);
            void GetFolder(out IShellItem folder);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem item);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr context, ref Guid handler, ref Guid wanted, out IntPtr result);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr context, ref Guid wanted, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        /// <summary>
        /// Shows the dialog and waits for the person to choose.
        /// </summary>
        /// <param name="title">The dialog's title. Windows shows its own when this is empty.</param>
        /// <param name="initialDirectory">The folder the dialog opens in. Windows opens where it last was when this is empty or is not a folder that exists.</param>
        /// <returns>The folder chosen, or null when the dialog was cancelled.</returns>
        internal static string Show(string title, string initialDirectory)
        {
            string retVal = null;
            IFileDialog dialog = (IFileDialog)new FileOpenDialog();

            try
            {
                dialog.GetOptions(out uint options);
                dialog.SetOptions(options | pickFolders | fileSystemOnly);

                if (false == string.IsNullOrWhiteSpace(title))
                    dialog.SetTitle(title);

                if (false == string.IsNullOrWhiteSpace(initialDirectory) && true == Directory.Exists(initialDirectory))
                {
                    Guid shellItem = typeof(IShellItem).GUID;

                    SHCreateItemFromParsingName(Path.GetFullPath(initialDirectory), IntPtr.Zero, ref shellItem, out IShellItem folder);
                    dialog.SetFolder(folder);
                }

                // Show answers 0 when a folder was chosen and an error code when the dialog was cancelled
                if (0 == dialog.Show(Form.ActiveForm?.Handle ?? IntPtr.Zero))
                {
                    dialog.GetResult(out IShellItem chosen);
                    chosen.GetDisplayName(fileSystemPath, out retVal);
                }
            }
            finally
            {
                Marshal.FinalReleaseComObject(dialog);
            }

            return retVal;
        }
    }
}
