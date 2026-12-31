# Changelog

Every release of GPAL, GPAL.Image, GPAL.OCR, GPAL.PDF, GPAL.SQLite, GPAL.MySQL, GPAL.PostgreSQL and GPAL.Runner, newest first. The add-on packages are released only when their own code changes.

## 2.0 (planned)

Members marked obsolete keep working through 1.x; 2.0 removes them.

- Close(bool) is removed; call Close()
- BrowserHelper.KillAllRunningProcesses(bool, IBrowser) is removed; call KillAllRunningProcesses(IBrowser)
- WithServiceAccountKey(GoogleServiceAccountKey) is removed and GoogleServiceAccountKey is internal; pass the key file
- ScrollElementVertical and ScrollElementHorizontal are removed; call ScrollVertical and ScrollHorizontal
- Check(), Check(out) and LastResult on GPAL.Network.Certificate, Ping and Port are removed; call CheckCertificate(out), Ping(out) and CheckPort(out)
- RunCommand(), RunCommand(out string) and LastExitCode on GPAL.Network.SSH are removed; call RunCommand(out CommandResult)
- JavaScriptResultStr and JavaScriptResultObj are removed; call WithScript(js) then ExecuteJavaScriptStr(out) or ExecuteJavaScriptObj(out)
- GPAL.Mail Sent and LastError are removed; call Send(out MailResult) or Receive(out MailResult)
- WithSelectFolder(bool) on GPAL.FileSelector is removed; call WithFileSelectorType(FileSelectorType)
- WithHiddenDesktop(bool) on GPAL.Browser and GPAL.Application is removed; call WithHiddenDesktop() or WithHiddenDesktop(name)

## 1.5.0

### GPAL

#### Added

- GPAL.FileSelector WithFileSelectorType picks what the browse button opens: the Open dialog, the Save As dialog or the folder dialog
- GPAL.File WithSubfolders makes a wildcard also match in the folders below its own, with or without going into junctions and links; SaveTo, CopyTo and MoveTo keep each file's path under the wildcard's folder
- GPAL.TreeView CheckedNodes gives the nodes whose box is checked, at every depth
- GPAL.TreeView ExpandAll and CollapseAll open and close every node, at every depth
- GPAL.WindowsTask sets a Windows Task Scheduler task that starts a program with its own command line: on a cron, once, at logon or when the computer starts; Remove takes it away and GetTasks lists tasks by the start of their name
- WithStartInTray opens a form that has WithMinimizeToTray in the tray, not on screen
- A form's Restore brings it back up from the tray or the taskbar and puts it in front
- GPAL.ListView SelectItem selects a row by its position and scrolls it into view
- GPAL.ListView and GPAL.TreeView WithSelectionAlwaysShown keeps the selection highlighted while another control has the focus
- GPAL.HiddenDesktop.AmIHidden is true when the program itself is running on a hidden desktop
- GPAL.Form WithCallback takes a FormClosingEventHandler, which runs before the form closes and keeps it open when it sets Cancel, or a FormClosedEventHandler, which runs once it has closed; ForEvent names the event
- GPAL.Cryptography GenerateKeyPair(out GPALKeys) makes a private key and its public key; ECDSAP384 and MLDSA65 sign and verify
- WithRespectCrawlDelay on GPAL.Browser waits the Crawl-delay a site's robots.txt asks for between visits to that site, and hands back the delay of the site last gone to
- GPAL.Runner runs workflow text while the program is running, from GPAL.RunnerWorkflow's WithText or WithFile, with WithVariables for the values that go in and come out; it needs the GPAL.Runner package

#### Changed

- WithHiddenDesktop("Default") is refused with an error, since Default is the desktop on the screen; the browser or application gets a hidden desktop of its own; GPAL.HiddenDesktop.Peek("Default") is refused too
- GPAL.HiddenDesktop CloseEverything closes the browsers and applications GPAL has on the desktop with their own Close first, and then the other programs that were started on it; a program started on another desktop is left alone
- GPAL.TreeView: before the tree is on screen, the last of Expand and Collapse on a node is what it shows
- GPAL.FileSelector chooses a folder in the Windows Select Folder dialog
- GPAL.Cryptography publishes its Hash and Verify lines as DEBUG events, not INFO
- GPAL.Logger writes a log whose file name has no extension
- GPAL.Logger writing to a database publishes no event of its own for each entry
- A cancelled GPAL.FileSelector dialog keeps the earlier choice
- WithObeyRobotsTxt reads robots.txt from a site's own port when the address names one
- OpenWindow with WithObeyRobotsTxt on goes to google.com when robots.txt disallows the address, as GoTo does

#### Fixed

- PuppeteerPort follows a browser that moves to a second process
- WithAutoUpdateWebDriver checks the driver in every driver folder a program uses
- The PatchDriver stealth setting patches the driver on Puppeteer and OttoMagic launches
- A JavaScript click on Puppeteer clicks an element inside a shadow root or a frame
- A Puppeteer click that falls back to JavaScript keeps its modifier keys
- A Puppeteer double click that falls back to JavaScript raises the dblclick event
- An event published from inside an event handler goes to the console and loggers only
- A Puppeteer click that reloads the frame it is in finishes without an exception
- Smaller fixes to exit codes on .NET Framework, Firefox and Chrome profile folders, and GPAL.ComboBox items

#### Deprecated

- WithSelectFolder(bool) on GPAL.FileSelector; call WithFileSelectorType(FileSelectorType)
- WithHiddenDesktop(bool) on GPAL.Browser and GPAL.Application; WithHiddenDesktop() gives a desktop of its own, WithHiddenDesktop(name) a shared one, and leaving it out is not hidden

### GPAL.Runner

#### Added

- First release: the C# compiler for GPAL.Runner, with Microsoft.CodeAnalysis.CSharp.Scripting; register it once at startup with GPALRunner.Register()

## 1.4.0

### GPAL

#### Added

- GPAL.Database works with SQLite, MySQL and PostgreSQL as well as SQL Server; WithDatabaseType picks one, and each needs its package
- Database Open() keeps one connection for every call until Close()
- Database AsOutput and WithReturnValue hand back a stored procedure's output parameters and return value
- Database WithKeyColumn lets Update and Delete build their own statement from the table and parameters
- RenderTo gathers input into one file: the converter as an HTML report, PDF, markdown or text table, the browser from its selected elements, and GPAL.PDF joining PDFs and pictures
- WithTrusted on a selector, and the OttoMagicTrusted engine, make clicks, fills and keys trusted input under OttoMagic
- Results by out: SSH RunCommand, RESTClient ListOpenAPIEndPoints, Browser ExecuteJavaScriptStr and ExecuteJavaScriptObj, Mail Send and Receive, YouTube Upload, ReplaceVideo and CreatePlaylist, and a received mail's SaveTo
- Gherkin But

#### Changed

- Execute closes its connection when done, as reads do; use Open() to carry a temp table or session from one call to the next
- On SQLite, MySQL and PostgreSQL, Execute(out List<int>) gives the rows each write changed
- A database given a server name and no WithDatabaseType connects to SQL Server
- Column names set in code overrule the names read in, in every output
- PrintToPDF keeps an element's own look on every engine; an element not found prints nothing and takes no file name
- YouTube Upload(file), ReplaceVideo(file), CreatePlaylist() and WaitForCompletion(), Credentials FetchAccessToken(out) and GetOtpCode(out), and a received mail's SaveTo(folder) keep the chain going; results come by out
- WithPageOrientation, WithSitemap, WithCallFilter, WithTokensFrom and WithPages lead on to the calls they set up
- A browser that closes during a workflow is reported once and the steps after it are skipped at once; it no longer ends the program on Puppeteer or Selenium
- A program that uses GPAL deploys about a third fewer files
- SQL Server sign-in with Microsoft Entra ID needs the Microsoft.Data.SqlClient.Extensions.Azure package added to the program
- A .NET Framework 4.8 program must deploy the .exe.config its build makes; an older one stops Microsoft.Bcl.AsyncInterfaces from loading

#### Fixed

- Database writes send WithParameterName parameters, a grid read no longer adds its columns to the parameters, and converting a database writes every row under the columns read
- Gherkin When leads on to Then, and Given takes And
- NewTab and CloseTab keep to the right tab when another tab closes, and CloseTab on the last tab skips the steps after it at once
- SendKey after WithSelector types into the matched element on every engine; on Selenium a letter keycode types the lowercase letter, as on the others
- FillInFrom replaces a field's text, AppendFrom adds after it and InsertFrom before it, on every engine and on fields a page manages itself; on a headless image match InsertFrom and AppendFrom go to the start and end, or where the click lands when the selector has an offset
- LeftDoubleClick on Puppeteer double clicks again, modifier keys included
- OttoMagic: MiddleClick and hidden-desktop fills are trusted input, a trusted click scrolls a covered element to the middle of the window and warns if it is still covered, and scripts left from an earlier session are cleared

#### Deprecated

- GPAL.Network Check(), Check(out) and LastResult; call CheckCertificate(out), Ping(out) and CheckPort(out)
- GPAL.Network.SSH RunCommand(), RunCommand(out string) and LastExitCode; call RunCommand(out CommandResult)
- Browser JavaScriptResultStr and JavaScriptResultObj; call WithScript(js) then ExecuteJavaScriptStr(out) or ExecuteJavaScriptObj(out)
- GPAL.Mail Sent and LastError; call Send(out MailResult) or Receive(out MailResult)

### GPAL.PDF

#### Added

- Writes PDFs for RenderTo with PDFium: joins PDFs, takes pages out of them, and makes pages from pictures

### GPAL.SQLite

#### Added

- First release: SQLite for GPAL.Database, with Microsoft.Data.Sqlite; register it once at startup with GPALSQLite.Register()

### GPAL.MySQL

#### Added

- First release: MySQL and MariaDB for GPAL.Database, with MySqlConnector; register it once at startup with GPALMySQL.Register()

### GPAL.PostgreSQL

#### Added

- First release: PostgreSQL for GPAL.Database, with Npgsql; register it once at startup with GPALPostgreSQL.Register()

## 1.3.0

### GPAL

#### Added

- GPAL.OCR reads text from a picture file, every page of a tif, a picture, a browser or application element, or a part of the screen, into a table, text or a text file; it needs the GPAL.OCR package
- GPAL.PDF reads a PDF's text into a table or text, and draws its pages as pictures or picture files, ready for GPAL.OCR; it needs the GPAL.PDF package
- WithRunAt(DateTime) has Windows start a form program once at a date and time, catching up after a start missed while the computer was off; GPAL.StartedAt says RunAt.Scheduled, and WithRunAt(RunAt.Never) removes it

#### Changed

- WithAllThatMatch with a count below 1 acts on one match and warns; WithAllThatMatch() with no count acts on every match
- Saving value lists to an xlsx file with a header asked writes the first row as a plain row, not a bold header
- Check() on GPAL.Network.Certificate, Ping and Port is renamed CheckCertificate(), Ping() and CheckPort(); Check() still works and warns until 2.0
- A peek gives the screen back sooner when its program stops responding

#### Fixed

- WaitFor(selector) waits for the selector as long as the unit of work's wait or the WithWaitFor setting, and up to three seconds when neither is set
- Filling a browser field with empty text clears it
- A browser download of a picture or plain text file that the browser shows in the tab saves the file
- A downloaded file is downloaded in full when the file at its path came from another url
- A failed download of a url leaves no earlier file at its path, with or without a browser
- Appending to a JSON file adds the rows to the list the file holds, keeping its text as written; a file that is not JSON is left as it is
- Appending to an xlsx file adds the rows below those on the matching sheet without repeating the header; a file that cannot be opened is left as it is
- Saving to an xlsx file with the header off writes every column, where columns past the names were dropped
- Saving a grid read from a page or an application keeps its first row
- ScrollWindowVerticalTo and ScrollWindowHorizontalTo work on OttoMagic

### GPAL.OCR

#### Added

- First release: reads text with Tesseract for GPAL.OCR, English included; register it once at startup with GPALOCR.Register()

### GPAL.PDF

#### Added

- First release: reads PDFs with PDFium for GPAL.PDF; register it once at startup with GPALPDF.Register()

## 1.2.0

### GPAL

#### Added

- GPAL.Network.SFtp, Ftp and Ftps download, upload, list and delete files on a server
- GPAL.Network.SSH runs a command on a server and hands back its output and exit code
- GPAL.Network.Certificate reads a server's TLS certificate: when it expires, who issued it, the names it covers and whether its chain is trusted
- GPAL.Network.Ping pings a server and times the reply
- GPAL.Network.Port says whether a TCP port on a server is open and how long it took to connect
- ScrollVerticalTo and ScrollHorizontalTo scroll an element to a position; ScrollWindowVerticalTo and ScrollWindowHorizontalTo scroll the window to one
- GPAL.Tray puts an icon in the system tray with a tooltip, a right-click menu and balloons
- WithMinimizeToTray sends a form to the tray when it is minimized; a double-click on the icon brings it back
- GPAL.Schedule runs a callback every so often with WithEvery, or at the times a cron names with WithCron
- WithRunAt has Windows start a form program at logon, into the tray, or when the computer starts, unseen; GPAL.StartedAt says which started it

#### Changed

- Application actions wait while the program is busy or not responding, up to 30 seconds
- ScrollElementVertical and ScrollElementHorizontal are now ScrollVertical and ScrollHorizontal; the old names still work

#### Fixed

- On OttoMagic, scrolling an element moves it by the pixels asked, as on Selenium and Puppeteer (OttoMagic 1.0.0.4)
- Mail uses the default ports when none are set, and writes GPALMail.yaml only on SaveSettings
- Each GPAL.Mail keeps its own settings file, so a file named on one does not change another
- GPAL.yaml, credentialsConfig.json, AIProvidersConfig.yaml and LLMDigestRules.yaml are written only when saved; a missing file means the defaults
- In GPAL.yaml, a match percentage of 0 and a placeholder, profile folder or archive list with no value mean the defaults
- CredentialsConfig.Save and DigestRulesConfig.Save keep what the file already holds, and leave a file they cannot read as it is
- An AIProvidersConfig.yaml keeps the built-in providers it does not name
- WithImageMatchingPercentage with no value uses the default, 67, and a browser's WithDownloadTimeoutInSec with no value uses GPAL's download timeout
- GPAL.LoadSettings with a file keeps the loggers, handlers and output control set in code
- A setting outside its range is set to the nearest value in range: match percentage 1 to 100, mail ports 1 to 65535, WithMaxMessages at least 1 (0 is every message), download timeout at least 1 second, typing delay and YAML alias limit at least 0
- GPAL.yaml does not hold the form control events are published to, and one already in a GPAL.yaml is ignored
- On applications, selector paths by text, name, value, automation id and class name find elements; text matches an element's name or its value
- An HRef selector path on an application looks the element up by its text
- On applications, ScrollVerticalSmall, ScrollVerticalLarge and their horizontal twins warn when the control cannot scroll that way, as the percent scrolls do
- On an application on a hidden desktop, an image selector is matched against the application's own window and clicked through the control under it
- FillInFrom replaces the whole text of a Notepad++ editor, where it kept only the first character
- Minimize, Maximize and Restore work on an application on a hidden desktop
- On a hidden desktop, a Win32 menu path is clicked through the window's own menu, including paths that name items Item N
- On a hidden desktop, clicking a Win32 toolbar button leaves the front window on the user's desktop in place
- On a hidden desktop, SendString, SendKey, PressModifierKey, hardware clicks, right clicks, Hover and MoveTo work on an application; a key with Ctrl or Alt, or a function key, runs the Win32 menu command it is the shortcut for
- On a hidden desktop, Focus moves the keyboard focus; a menu bar item opens its menu, and an item on an open menu is clicked or hovered
- Reading an image from the clipboard waits while another program has the clipboard open
- A greyed out menu item clicked through the window's menu is not run, and a warning says so
- With WithAutoUpdateWebDriver, each Selenium browser launched after another has closed updates its driver again
- With WithUserAgentFromBrowser, a headless PuppeteerPipe or PuppeteerPipeHW browser reads its user agent from the browser
- With WithUserAgentFromBrowser, a failed user agent lookup leaves the engine as asked and closes the browser it started

## 1.1.4

### GPAL

#### Changed

- GPAL is licensed under the Apache License 2.0, and so is every earlier version

## 1.1.3

### GPAL

#### Changed

- InFrame and InShadowDom wait for their frame or shadow host as long as an action waits for its selector

#### Fixed

- A headless Puppeteer click on an item in an open menu clicks it; the menu no longer closes first
- Entering a same-origin iframe on Puppeteer no longer logs a CDP error

## 1.1.2

### GPAL

#### Changed

- A selector search logs one line with what it found and matched; after a WaitFor, with how long the wait took
- A wait on document.ready logs one line with the status and time, and a warning when the wait runs out
- StartWorkflow logs "Workflow started"

#### Fixed

- The GPAL version and start time are logged when a program turns on console output with WithPublishToConsole
- A splitter is tall enough for every control in its panes; the last one was cut off
- InMainDom, InFrame and InShadowDom publish a failed switch instead of throwing it; a browser that is gone still ends the workflow
- A Selenium browser whose session is lost, or whose windows are all closed, ends the workflow at the next action

## 1.1.1

### GPAL

#### Fixed

- FullScreen works on the Puppeteer engines
- Headless Chrome and Edge maximize and go full screen at the screen's size, not 800x600
- WithWindowSize resizes a browser that is already open
- Restore brings a full screen window back
- A Google service account key file is read correctly

#### Deprecated

- WithServiceAccountKey(GoogleServiceAccountKey); pass the key file or its JSON

## 1.1.0

### GPAL

#### Changed

- Close() ends the browser and its web driver; Release() leaves a browser running
- A selector string is read as CSS or XPath, never both

#### Deprecated

- Close(bool) and KillAllRunningProcesses(bool, IBrowser)

#### Removed

- WithCDPDebugPipe; use AutomationEngine.PuppeteerPipe

#### Added

- .NET 10 build beside the .NET Framework 4.8 build
- Archives open like folders; GPALFile.SaveTo writes zip, gz, tar and 7z
- GPAL.Notify: Slack, Teams, Discord, Google Chat, Telegram, ntfy or any webhook
- Clipboard in and out on browsers and applications
- Applications wait, match and search as browsers do

#### Fixed

- Hidden desktops, tabs and windows on every engine
- Many converter fixes: any format converts to any other without losing data
- Smaller fixes to REST, database parameters and file reading

### GPAL.Image

#### Added

- .NET 10 build beside the .NET Framework 4.8 build

## 1.0.2

### GPAL

#### Changed

- OttoMagic uploads recognize more file types
- Greyed list view rows cannot be ticked
- A button attached with WithCallbackOffUIThread ignores clicks while its handler is running

#### Added

- One-time passwords on GPAL.Credentials: WithOtpSecret, WithOtpQRCode, GetOtpCode and SaveOtpSecretsTo
- GPAL.RegisterQRCodeReader
- List views: WithTickAll, CheckItem and UncheckItem

#### Fixed

- Programs built from the package on .NET Framework get System.ValueTuple.dll
- Placeholders show in inputs, text areas and file selectors, and never become the value
- Password inputs show their placeholder as text

### GPAL.Image

#### Added

- Reads the QR codes WithOtpQRCode takes, phone photos of a screen included

## 1.0.1

### GPAL

#### Changed

- Downloads go straight to the download folder by default; WithPromptForDownload(true) turns the Save As prompt back on
- Network idle on Selenium with Chrome and Edge is counted from the browser, with nothing run in the page
- Network idle waits check every half second
- The stealth Google referrer goes with every GoTo and Get until ClearReferrer or WithUseReferrer clears or replaces it

#### Added

- GPAL.VK_ESCAPE

#### Fixed

- PuppeteerPipe and PuppeteerPipeHW work on Chrome and Edge
- Network idle on Puppeteer
- Drag and drop starts at the selector offset on every engine
- Smaller fixes to downloads, form filling, window sizing and logging

### GPAL.Image

- Released alongside GPAL 1.0.1; no changes

## 1.0.0

### GPAL

- First release

### GPAL.Image

- First release
