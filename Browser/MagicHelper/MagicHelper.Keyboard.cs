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

using static GenerallyPositive.Enums;

namespace GenerallyPositive.Browser
{
    public partial class MagicHelper
    {
        /// <summary>
        /// Press the specified modifier keys
        /// </summary>
        /// <param name="modifierKeys"></param>
        public void PressModifierKey(ModifierKeys modifierKeys)
        {
            Client.PressModifierKey(modifierKeys).Execute();
        }

        /// <summary>
        /// Press the specified modifier keys
        /// </summary>
        /// <param name="modifierKeys"></param>
        public void ReleaseModifierKey(ModifierKeys modifierKeys)
        {
            Client.ReleaseModifierKey(modifierKeys).Execute();
        }

        /// <summary>
        /// Focuses an element by ID
        /// <example>browser.MagicHelper.Focus("element123");</example>
        /// </summary>
        /// <param name="elementId">The element ID</param>
        public void Focus(string elementId)
        {
            Client.Focus(elementId).Execute();
        }

        /// <summary>
        /// Fires a change event on an element by ID
        /// <example>browser.MagicHelper.FireChangeEvent("element123");</example>
        /// </summary>
        /// <param name="elementId">The element ID</param>
        public void FireChangeEvent(string elementId)
        {
            Client.FireChangeEvent(elementId).Execute();
        }

        public void SetRange(string elementId, int rangeValue)
        {
            Client.SetRange(elementId).WithRangeValue(rangeValue).Execute();
        }

        /// <summary>
        /// Sets the value of a destination element from a source element, by CSS selector
        /// <example>browser.MagicHelper.SetValueFromElement("#source", "#dest");</example>
        /// </summary>
        /// <param name="srcSelector">CSS selector identifying the source element to read the value from</param>
        /// <param name="destElementId">CSS selector identifying the destination element whose value is set</param>
        public void SetValueFromElement(string srcSelector, string destElementId)
        {
            Client.SetValueFrom(destElementId).WithElementId(srcSelector).Execute();
        }

        /// <summary>
        /// Append text to an element
        /// <example>browser.MagicHelper.FillInAppend("input123", "Hello World");</example>
        /// </summary>
        /// <param name="elementId">The element ID</param>
        /// <param name="text">The text to input</param>
        public void FillInAppend(string elementId, string text)
        {
            Client.FillInAppend(elementId).WithText(text).Execute();
        }

        /// <summary>
        /// Inserts text before the current value of an element
        /// <example>browser.MagicHelper.FillInInsert("input123", "Hello World");</example>
        /// </summary>
        /// <param name="elementId">The element ID</param>
        /// <param name="text">The text to input</param>
        public void FillInInsert(string elementId, string text)
        {
            Client.FillInInsert(elementId).WithText(text).Execute();
        }

        /// <summary>
        /// Overwrite the text of an element
        /// <example>browser.MagicHelper.FillInOverwrite("input123", "Hello World");</example>
        /// </summary>
        /// <param name="elementId">The element ID</param>
        /// <param name="text">The text to input</param>
        public void FillInOverwrite(string elementId, string text)
        {
            Client.FillInOverwrite(elementId).WithText(text).Execute();
        }

        /// <summary>
        /// Sends a single key
        /// <example>browser.MagicHelper.SendKey("Enter");</example>
        /// </summary>
        /// <param name="vkcode">The Windows virtual-key code of the key to send</param>
        public void SendKey(byte vkcode)
        {
            Client.SendKey(vkcode).Execute();
        }

        /// <summary>
        /// Types text at the focused element through the browser's own input pipeline, so the page reads the keys as
        /// trusted. Overwrite clears the element first, Append and Insert type at its end or its start.
        /// <example>browser.MagicHelper.TrustedType("Hello", WriteMode.Overwrite);</example>
        /// </summary>
        /// <param name="text">The text to type</param>
        /// <param name="writeMode">Overwrite, Append or Insert</param>
        /// <returns>True when the text was typed, false where the browser has no debugger to attach</returns>
        public bool TrustedType(string text, WriteMode writeMode)
        {
            return true == Client.TrustedType(text, writeMode).Execute<bool>();
        }

        /// <summary>
        /// Presses one key at the focused element through the browser's own input pipeline, so the page reads it as
        /// trusted.
        /// <example>browser.MagicHelper.TrustedKey(GPAL.VK_RETURN);</example>
        /// </summary>
        /// <param name="vkcode">The Windows virtual-key code of the key to press</param>
        /// <returns>True when the key was pressed, false where the browser has no debugger to attach</returns>
        public bool TrustedKey(byte vkcode)
        {
            return true == Client.TrustedKey(vkcode).Execute<bool>();
        }

        /// <summary>
        /// Sends a string of text
        /// <example>browser.MagicHelper.SendString("Hello World");</example>
        /// </summary>
        /// <param name="text">The text to send</param>
        /// <param name="delayMs">Inter-character pacing delay in milliseconds, forwarded to OttoMagic as "typingDelay". 0 sends the whole string atomically.</param>
        public void SendString(string text, int delayMs = 0)
        {
            Client.SendString(text, delayMs).Execute();
        }
    }
}
