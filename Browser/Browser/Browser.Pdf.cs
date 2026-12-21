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

#define DONOTUSECDP // which solution to use for printDomElement

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using static GenerallyPositive.Enums;

// Desktops aliases the static HiddenDesktop class, which the HiddenDesktop property hides in this file.

namespace GenerallyPositive.Browser
{
    public partial class Browser
    {
        /// <summary>
        /// Sets the page orientation (Portrait/Landscape) used by <see cref="PrintToPDF"/> and <see cref="RenderTo"/>.
        /// </summary>
        /// <param name="pageOrientation">Desired page orientation</param>
        /// <returns>Fluent interface to write your workflow</returns>
        public IAllowPrintDomElement WithPageOrientation(PageOrientation pageOrientation)
        {
            BrowserSettings.PageOrientation = pageOrientation;
            return this;
        }
        // GPAL.Browser.GoTo("ebay.com").WithSelector(selectorToPrint).PrintToPDF("filename.pdf"); // print element and contents
        // GPAL.Browser.GoTo("ebay.com").WithSelector(first).WithSelector(second).PrintToPDF("filename.pdf"); // one pdf each
        // GPAL.Browser.GoTo("ebay.com").PrintToPDF("filename.pdf"); // print whole page
        /// <summary>
        /// Prints each selector in the unit of work to its own PDF, or the whole page with no selector.<br/>
        /// An action: honors .WaitFor and ends the unit of work.<br/>
        /// File names come from <see cref="GPALFile.Next"/>: your names in order, then names built from the last.
        /// Written files are in ReturnFilenames.
        /// </summary>
        /// <param name="gpalFile">GPALFile to save the PDFs to</param>
        /// <returns>Fluent interface to write your workflow</returns>
        public IAllowBrowserActionOrAnySelector PrintToPDF(GPALFile gpalFile)
        {
            if (true == InAction(WaitTime.Never < CurrentUOW.WaitForInMs))
                foreach (string selectorPath in PrintSelectorPaths())
                    PrintOneToPDF(selectorPath, gpalFile);

            // No GetSetCurrentUrl: a separate browser renders the pdf, so this one stays put.

            return this;
        }
        // GPAL.Browser.GoTo("ebay.com").WithSelector(first).WithSelector(second).RenderTo("filename.pdf"); // one pdf, a page each
        /// <summary>
        /// Gathers each selector in the unit of work into one file, in selector order, or the whole page with no
        /// selector. PrintToPDF writes a PDF for each element; RenderTo writes one file of them all. The file's
        /// extension picks what is made:<br/>
        /// .pdf: each element on a page of its own, printed by a headless Chrome or Edge, which opens no window; it
        /// needs one of them installed. A Firefox workflow prints with Chrome, or Edge without it.<br/>
        /// .html or .htm: the elements with the page's styles, as the PDF is printed from.<br/>
        /// .md: each element's content as markdown under a heading of its selector.<br/>
        /// .txt: each element's text under a heading of its selector.<br/>
        /// An action: honors .WaitFor and ends the unit of work. An element that cannot be found or read is left out
        /// with an event naming it, and the rest is rendered. The file takes its next name, the way GPALFile.Next
        /// names files, when there is something to write.
        /// </summary>
        /// <example>
        /// <code>
        /// GPAL.Browser
        ///     .GoTo("https://example.com")
        ///     .WithSelector("h1")
        ///     .WithSelector("p")
        ///     .RenderTo((GPALFile)@"C:\reports\example.pdf");
        /// </code>
        /// </example>
        /// <param name="gpalFile">The file to write; its extension picks the format</param>
        /// <returns>Fluent interface to write your workflow</returns>
        public IAllowBrowserActionOrAnySelector RenderTo(GPALFile gpalFile)
        {
            if (true == InAction(WaitTime.Never < CurrentUOW.WaitForInMs))
            {
                string extension = RenderExtension(gpalFile?.Filename);

                if (true == string.IsNullOrEmpty(gpalFile?.Filename))
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, "Nothing said what to render to. Pass RenderTo the file to write", BrowserSettings.Browser, GPALObjectType.Browser);
                else if (0 <= gpalFile.Filename.IndexOfAny(Path.GetInvalidPathChars()))
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"[{gpalFile.Filename}] holds a character Windows does not take in a file name, so nothing was written", BrowserSettings.Browser, GPALObjectType.Browser);
                else if (".html" != extension && ".htm" != extension && ".pdf" != extension && ".md" != extension && ".txt" != extension)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"RenderTo writes .html, .pdf, .md or .txt, so nothing was written to [{gpalFile.Filename}]", BrowserSettings.Browser, GPALObjectType.Browser);
                else
                {
                    // each element's selector and its page, in selector order
                    List<KeyValuePair<string, string>> parts = new List<KeyValuePair<string, string>>();

                    foreach (string selectorPath in PrintSelectorPaths())
                    {
                        try
                        {
                            string html = ElementHtml(selectorPath);

                            if (null == html)
                                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{selectorPath}] was not found or had nothing in it, so it is left out", BrowserSettings.Browser, GPALObjectType.Browser);
                            else
                                parts.Add(new KeyValuePair<string, string>(selectorPath, html));
                        }
                        catch (GPALException)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{selectorPath}] could not be read, so it is left out", BrowserSettings.Browser, GPALObjectType.Browser, ex);
                        }
                    }

                    if (0 == parts.Count)
                        GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"Nothing on the page could be rendered, so [{gpalFile.Filename}] was not written", BrowserSettings.Browser, GPALObjectType.Browser);
                    else
                        WriteRendered(gpalFile, extension, parts);
                }
            }

            // No GetSetCurrentUrl: the page is read where it is, so this browser stays put.

            return this;
        }
        /// <summary>
        /// The css path of each selector in the unit of work, in order, or "html" for the whole page with no selector.
        /// A selector whose element was not found has no path and prints nothing.
        /// </summary>
        /// <returns>The css paths to print</returns>
        private List<string> PrintSelectorPaths()
        {
            List<string> selectorPaths = new List<string>();
            bool named = false;

            foreach (Selector selector in CurrentUOW.WithSelectorList)
                if (SelectorType.Selector == selector.SelectorType   // we don't look up data literals
                    && 0 < (selector.SelectorPaths?.Count ?? 0)
                    && false == string.IsNullOrEmpty(selector.SelectorPaths[0].SelectorPath))
                {
                    named = true;

                    // Printing needs a css path. For an image selector, use the css of the element under the
                    // image; for XPath, the css of the matched element.
                    string css = SelectorPathType.Image == selector.SelectorPaths[0].SelectorPathType
                        ? ElementHelper.CssUnderImage(this, selector)
                        : SelectorPathType.Xpath == selector.SelectorPaths[0].SelectorPathType
                            ? ElementHelper.CssForXPath(this, selector)
                            : selector.SelectorPaths[0].SelectorPath;

                    if (null != css)
                        selectorPaths.Add(css);
                }

            if (false == named)
                selectorPaths.Add("html");

            return selectorPaths;
        }
        /// <summary>
        /// Prints one element, named by its css path, to the next file of <paramref name="gpalFile"/>. An element
        /// that was not found or has nothing in it prints nothing and takes no file name.
        /// </summary>
        /// <param name="selectorPath">Css path of the element to print, "html" for the whole page</param>
        /// <param name="gpalFile">The file whose next name is written</param>
        private void PrintOneToPDF(string selectorPath, GPALFile gpalFile)
        {
            string fullHtml = ElementHtml(selectorPath);

            if (null == fullHtml)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{selectorPath}] was not found or had nothing in it, so nothing was printed", BrowserSettings.Browser, GPALObjectType.Browser);
            else
                PrintHtmlToPDF(selectorPath, fullHtml, gpalFile.Next);
        }
        /// <summary>
        /// One element as a page of its own: the element under the page's styles, null when it was not found or has
        /// nothing in it. The element carries its computed style, the browser's final say on how it looks with what
        /// it takes from the elements around it, in its style attribute, so it keeps its fonts and colors once it is
        /// out of the page. Its place on the page is set back to plain flow, with no position, margins, transforms or
        /// height, so it cannot print off the page or on every page; its width is kept, up to the page's. Text fill
        /// colors are left out, since Chrome gives them as the element's color and they would override the colors of
        /// the elements inside it, and the line height is kept as a ratio of the font size, so the elements inside
        /// set their own. OttoMagic builds the same page in the extension, the same way.
        /// </summary>
        /// <param name="selectorPath">Css path of the element, "html" for the whole page</param>
        /// <returns>The page, or null</returns>
        private string ElementHtml(string selectorPath)
        {
            string fullHtml = null;

            if (true == BrowserSettings.UseOttoMagic)
                fullHtml = MagicHelper.GetContentAndCss(selectorPath);
            else
            {
                // ExecuteJavaScript, not ExecuteJavaScriptObj. These scripts use a top level return, which Puppeteer
                // rejects; ExecuteJavaScript retries inside a function, while ExecuteJavaScriptObj returns null. An
                // element that is not on the page gives nothing.
                string elementContent = BrowserHelper.ExecuteJavaScript(BrowserSettings.Browser, $@"
                    var element = document.querySelector('{selectorPath}');
                    if (!element)
                        return '';
                    var copy = element.cloneNode(true);
                    var style = window.getComputedStyle(element);
                    var place = /^(position|top|left|right|bottom|inset.*|z-index|float|clear|margin.*|height|min-.*|max-.*|block-size|transform.*|translate|rotate|scale|perspective.*|offset.*|transition.*|animation.*|will-change|line-height|print-color-adjust|-webkit-print-color-adjust|-webkit-text-fill-color|-webkit-text-stroke-color|caret-color|text-emphasis-color)$/;
                    var frozen = '';
                    for (var i = 0; i < style.length; i++) {{
                        if (!place.test(style[i]))
                            frozen += style[i] + ': ' + style.getPropertyValue(style[i]) + '; ';
                    }}
                    var lineHeight = parseFloat(style.lineHeight);
                    var fontSize = parseFloat(style.fontSize);
                    if (lineHeight > 0 && fontSize > 0)
                        frozen += 'line-height: ' + (lineHeight / fontSize).toFixed(3) + '; ';
                    frozen += 'position: static !important; float: none !important; transform: none !important; translate: none !important; rotate: none !important; scale: none !important; margin: 0 !important; z-index: auto !important; max-width: 100% !important; ';
                    copy.setAttribute('style', frozen);
                    return copy.outerHTML;
                ");

                // the page's own rules, each stylesheet the page can read
                string cssContent = BrowserHelper.ExecuteJavaScript(BrowserSettings.Browser, @"
                    var css = '';
                    var stylesheets = document.styleSheets;
                    for (var i = 0; i < stylesheets.length; i++) {
                        try {
                            var rules = stylesheets[i].cssRules;
                            for (var j = 0; j < rules.length; j++) {
                                css += rules[j].cssText + ' ';
                            }
                        } catch (e) { /* Ignore cross-origin stylesheet errors */ }
                    }
                    return '<style>' + css + '</style>';
                ");

                if (false == string.IsNullOrWhiteSpace(elementContent))
                    fullHtml = $@"<html><head>{cssContent}</head><body>{elementContent}</body></html>";
            }

            if (true == string.IsNullOrWhiteSpace(InsideOf(fullHtml, "body")))
                fullHtml = null;
            else
            {
                // The page cannot read cross-domain (CDN) stylesheet rules, so add a <link> for each stylesheet for the
                // printing browser to load, and a <base> of the page url for relative urls. On OttoMagic this needs Allow
                // user scripts; on failure nothing is added. One expression, since a top level return is a syntax error
                // on OttoMagic and Puppeteer; only Selenium gets "return ".
                string linksScript = @"(function () {
                    var head = '<base href=""' + location.href.replace(/""/g, '&quot;') + '"">';
                    var links = document.querySelectorAll('link[rel~=""stylesheet""][href]');
                    for (var i = 0; i < links.length; i++)
                        head += '<link rel=""stylesheet"" href=""' + links[i].href.replace(/""/g, '&quot;') + '"">';
                    return head;
                })()";
                string pageLinks = BrowserHelper.ExecuteJavaScript(this, true == UseSelenium ? "return " + linksScript : linksScript);

                if (true == pageLinks?.StartsWith("<base"))
                {
                    int head = fullHtml.IndexOf("<head>", StringComparison.OrdinalIgnoreCase);

                    fullHtml = 0 <= head
                        ? fullHtml.Insert(head + "<head>".Length, pageLinks)
                        : pageLinks + fullHtml;
                }
            }

            return fullHtml;
        }
        /// <summary>
        /// The page settings for printing. Chrome's command line has --print-to-pdf and --no-pdf-header-footer and
        /// nothing for orientation, margins or backgrounds, so @page and print-color-adjust carry them. A style
        /// before html is moved into the head by the parser.
        /// </summary>
        /// <returns>The style element</returns>
        private string PageCss()
        {
            return "<style>@page { size: "
                + (PageOrientation.Landscape == BrowserSettings.PageOrientation ? "landscape" : "portrait")
                + "; margin: 0; } html { -webkit-print-color-adjust: exact; print-color-adjust: exact; }</style>";
        }
        /// <summary>
        /// What is between the head tags or the body tags of a page ElementHtml built, empty when it has none. The
        /// element in the body can hold head and body tags of its own when it is the whole page, so the head ends at
        /// the first close after it opens and the body at the last.
        /// </summary>
        /// <param name="html">The page</param>
        /// <param name="tag">head or body</param>
        /// <returns>The inside of the tag</returns>
        private static string InsideOf(string html, string tag)
        {
            string retVal = string.Empty;
            int open = html?.IndexOf($"<{tag}>", StringComparison.OrdinalIgnoreCase) ?? -1;
            int start = open + tag.Length + 2;
            int close = 0 > open ? -1
                : "head" == tag ? html.IndexOf($"</{tag}>", start, StringComparison.OrdinalIgnoreCase)
                : html.LastIndexOf($"</{tag}>", StringComparison.OrdinalIgnoreCase);

            if (0 <= open && close >= start)
                retVal = html.Substring(start, close - start);

            return retVal;
        }
        /// <summary>
        /// Prints a page built by ElementHtml to one PDF file.
        /// </summary>
        /// <param name="selectorPath">Css path of the element, for the event</param>
        /// <param name="fullHtml">The page to print</param>
        /// <param name="outputFile">The file to write, already named by .Next</param>
        private void PrintHtmlToPDF(string selectorPath, string fullHtml, GPALFile outputFile)
        {
#if DONOTUSECDP
        #region NEW get the browser to print to pdf without CDP
            // Step 1: the page settings go in the html, in standards mode as the page was
            string pageCss = PageCss();
            string outputHtmlPath = $"{outputFile.Filename}.html";

            // Step 2: Save the HTML to a file
            FileHelper.EnsureFolderFor(outputHtmlPath);
            File.WriteAllText(outputHtmlPath, "<!DOCTYPE html>" + pageCss + fullHtml);

            // Step 3: a headless chrome or edge of its own prints the file and exits, waiting up to 30 seconds; a
            // firefox workflow prints with chrome when it is installed, otherwise edge
            if (true == HeadlessPrinter.PrintHtmlToPdf(outputHtmlPath, outputFile.Filename, BrowserSettings.BrowserType, 30000, "PrintToPDF", GPALEventType.WARNING, BrowserSettings.Browser, GPALObjectType.Browser))
                GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Printed [{selectorPath}] to [{outputFile.Filename}]", BrowserSettings.Browser, GPALObjectType.Browser);

            // Step 4: Clean up temporary files
            try
            {
                File.Delete(outputHtmlPath);
            }
            catch (GPALException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // the temporary html could not be removed, such as when it is in use
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{outputHtmlPath}] could not be removed", BrowserSettings.Browser, GPALObjectType.Browser, ex);
            }
        #endregion NEW get the browser to print to pdf without CDP
#else
    #region OLD use CDP to page.PrintToPDF a window
    BrowserHelper.ExecuteJavaScript(@"
        var newWindow = window.open('', '_blank');
        newWindow.document.open();
        newWindow.document.write('<html><head>' + arguments[0] + '</head><body>' + arguments[1] + '</body></html>');
        newWindow.document.close();
        newWindow.focus();
    ", browserSettings.Browser, new { cssContent, elementContent });

    // Wait for the new window to load
    System.Threading.Thread.Sleep(2000);

    // Switch to the new window
    var windows = browserSettings.BrowserDriver.WindowHandles;
    browserSettings.BrowserDriver.SwitchTo().Window(windows[windows.Count - 1]);

    // Define print settings
    var printSettings = new Dictionary<string, object>
    {
        { "printBackground", true },
        { "landscape", false }
    };

    // Execute the print command
    dynamic result = null;

    if (BrowserType.Chrome == browserSettings.BrowserType)
        result = BrowserHelper.ExecuteCdp(browserSettings.BrowserDriver, "Page.printToPDF", printSettings);
    else if (BrowserType.Edge == browserSettings.BrowserType)
        result = BrowserHelper.ExecuteCdp(browserSettings.BrowserDriver, "Page.printToPDF", printSettings);
    else
        GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{browserSettings.BrowserType}] does not support Page.printToPDF", browserSettings.Browser, GPALObjectType.Browser);

    var resultDict = result as IDictionary<string, object>;

    if (resultDict != null && resultDict.ContainsKey("data"))
    {
        // Decode the PDF data
        var pdfData = Convert.FromBase64String(resultDict["data"].ToString());
        // Save the PDF to a file
        FileHelper.EnsureFolderFor(outputFile.Filename);
        System.IO.File.WriteAllBytes(outputFile.Filename, pdfData);
    }

    browserSettings.BrowserDriver.Close();
    windows = browserSettings.BrowserDriver.WindowHandles;
    browserSettings.BrowserDriver.SwitchTo().Window(windows[windows.Count - 1]);
    #endregion OLD use CDP to page.PrintToPDF a window
#endif
        }
        /// <summary>
        /// The elements written in the format the extension names, to the file's next name. The document is built
        /// first, so nothing is written unless it is ready. A file this call made is removed when its write breaks
        /// partway; a file that was there before is never removed.
        /// </summary>
        /// <param name="gpalFile">The file whose next name is written</param>
        /// <param name="extension">.pdf, .html, .htm, .md or .txt</param>
        /// <param name="parts">Each element's css path and its page, in selector order</param>
        private void WriteRendered(GPALFile gpalFile, string extension, List<KeyValuePair<string, string>> parts)
        {
            string name = null;
            bool existed = false;
            DateTime? savingAt = null;
            string title = Path.GetFileNameWithoutExtension(gpalFile.Filename);

            try
            {
                string document = ".md" == extension ? RenderedText(title, parts, true)
                    : ".txt" == extension ? RenderedText(title, parts, false)
                    : RenderedHtml(title, parts);

                name = gpalFile.Next.Filename;
                existed = File.Exists(name);
                FileHelper.EnsureFolderFor(name);

                savingAt = DateTime.UtcNow;

                if (".pdf" == extension)
                    RenderPdf(name, document, parts.Count, existed, savingAt.Value);
                else
                {
                    File.WriteAllText(name, document);
                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Rendered [{parts.Count}] elements into [{name}]", BrowserSettings.Browser, GPALObjectType.Browser);
                }
            }
            catch (GPALException)
            {
                throw;
            }
            catch (Exception ex)
            {
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{name ?? gpalFile.Filename}] could not be written", BrowserSettings.Browser, GPALObjectType.Browser, ex);

                if (null != savingAt && false == existed)
                    RemoveRendered(name);
            }
        }
        /// <summary>
        /// The HTML printed to a PDF by a headless Chrome or Edge, the wait growing by 10 seconds for each element
        /// after the first, up to five minutes. The HTML is written beside the PDF under a name of its own and removed
        /// after on every path. The PDF counts as printed only when the file was written after the print began; a
        /// file this call made and a failed print left behind is removed, and one that was there before is not.
        /// </summary>
        /// <param name="name">The PDF to write</param>
        /// <param name="html">The document to print</param>
        /// <param name="elements">How many elements it holds</param>
        /// <param name="existed">Whether the PDF was there before</param>
        /// <param name="startedUtc">When the write began</param>
        private void RenderPdf(string name, string html, int elements, bool existed, DateTime startedUtc)
        {
            string htmlPath = $"{name}.{Guid.NewGuid():N}.html";
            int waitMs = Math.Min(300000, 30000 + (elements - 1) * 10000);

            try
            {
                File.WriteAllText(htmlPath, html);

                bool exitedCleanly = HeadlessPrinter.PrintHtmlToPdf(htmlPath, name, BrowserSettings.BrowserType, waitMs, "RenderTo", GPALEventType.ERROR, BrowserSettings.Browser, GPALObjectType.Browser);
                bool printed = true == File.Exists(name) && File.GetLastWriteTimeUtc(name) >= startedUtc.AddSeconds(-2);

                if (true == exitedCleanly && true == printed)
                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Rendered [{elements}] elements into [{name}]", BrowserSettings.Browser, GPALObjectType.Browser);
                else if (true == exitedCleanly)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR, $"The printing browser finished but wrote no [{name}]", BrowserSettings.Browser, GPALObjectType.Browser);
                else if (false == existed)
                    RemoveRendered(name);
            }
            finally
            {
                RemoveRendered(htmlPath);
            }
        }
        /// <summary>
        /// A file RenderTo wrote for its own use, or began and could not finish, removed.
        /// </summary>
        /// <param name="path">The file to remove</param>
        private void RemoveRendered(string path)
        {
            try
            {
                if (true == File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex)
            {
                GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"[{path}] could not be removed", BrowserSettings.Browser, GPALObjectType.Browser, ex);
            }
        }
        /// <summary>
        /// The elements as one page: the page settings and the page's styles once, as every element comes from the
        /// same page, then each element, each after the first starting a new printed page.
        /// </summary>
        /// <param name="title">The document's title</param>
        /// <param name="parts">Each element's css path and its page</param>
        /// <returns>The HTML</returns>
        private string RenderedHtml(string title, List<KeyValuePair<string, string>> parts)
        {
            StringBuilder html = new StringBuilder();

            html.Append("<!DOCTYPE html>").Append(PageCss()).Append("<html><head><meta charset=\"utf-8\"><title>").Append(WebUtility.HtmlEncode(title)).Append("</title>")
                .Append(InsideOf(parts[0].Value, "head")).Append("</head><body>");

            for (int part = 0; part < parts.Count; part++)
                html.Append(0 == part ? "<div>" : "<div style=\"break-before: page\">").Append(InsideOf(parts[part].Value, "body")).Append("</div>");

            html.Append("</body></html>");

            return html.ToString();
        }
        /// <summary>
        /// The elements as markdown or plain text: the title, then each element under a heading of its css path. Scripts,
        /// styles and the like are taken out first, so only what the page shows is written.
        /// </summary>
        /// <param name="title">The document's title</param>
        /// <param name="parts">Each element's css path and its page</param>
        /// <param name="asMarkdown">Markdown, or plain text</param>
        /// <returns>The document</returns>
        private static string RenderedText(string title, List<KeyValuePair<string, string>> parts, bool asMarkdown)
        {
            StringBuilder text = new StringBuilder();
            ReverseMarkdown.Config config = new ReverseMarkdown.Config { GithubFlavored = true };

            config.Formatting.RemoveComments = true;
            config.Links.SmartHref = true;
            config.Tags.Unknown = ReverseMarkdown.Config.UnknownTagsOption.Bypass;

            if (true == asMarkdown)
                text.Append("# ").Append(title).Append("\n\n");
            else
                text.Append(title).Append(Environment.NewLine).Append(new string('=', title.Length)).Append(Environment.NewLine).Append(Environment.NewLine);

            foreach (KeyValuePair<string, string> part in parts)
            {
                HtmlAgilityPack.HtmlDocument shown = new HtmlAgilityPack.HtmlDocument();

                shown.LoadHtml(InsideOf(part.Value, "body"));

                foreach (HtmlAgilityPack.HtmlNode hidden in shown.DocumentNode.SelectNodes("//script | //style | //noscript | //template | //head")?.ToList() ?? new List<HtmlAgilityPack.HtmlNode>())
                    hidden.Remove();

                if (true == asMarkdown)
                    text.Append("## `").Append(part.Key.Replace("`", "'")).Append("`\n\n")
                        .Append(new ReverseMarkdown.Converter(config).Convert(shown.DocumentNode.InnerHtml).Replace("\r\n", "\n").Trim()).Append("\n\n");
                else
                    text.Append(part.Key).Append(Environment.NewLine).Append(new string('-', part.Key.Length)).Append(Environment.NewLine)
                        .Append(HtmlToOptimizedMarkdown.HtmlToPlainText(shown.DocumentNode.InnerHtml).Replace("\n", Environment.NewLine)).Append(Environment.NewLine).Append(Environment.NewLine);
            }

            return text.ToString();
        }
        /// <summary>
        /// A file name's extension, lower case with its dot, read from the name itself, since Path.GetExtension
        /// throws on .NET Framework for a name holding a character such as | or ".
        /// </summary>
        /// <param name="path">The file name</param>
        /// <returns>The extension, or empty</returns>
        private static string RenderExtension(string path)
        {
            string retVal = string.Empty;
            string name = path ?? string.Empty;
            int dot = name.LastIndexOf('.');
            int folder = Math.Max(name.LastIndexOf('\\'), name.LastIndexOf('/'));

            if (dot > folder)
                retVal = name.Substring(dot).ToLowerInvariant();

            return retVal;
        }
    }
}
