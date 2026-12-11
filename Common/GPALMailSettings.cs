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

using MimeKit;
using System.Collections.Generic;

namespace GenerallyPositive
{
    /// <summary>
    /// Backing storage for <see cref="GPALMail"/>: server connection settings (IMAP/POP/SMTP host, port, credentials),
    /// the email envelope (from/to/cc/bcc, subject, body, attachments), and any messages retrieved via <see cref="GPALMail.Receive"/>.
    /// </summary>
    internal class GPALMailSettings
    {
        public string IMAPServerName { get; set; }
        public string POPServerName { get; set; }
        public string SMTPServerName { get; set; }
        // The ports used when none is set, the same ones the With...PortNum methods default to.
        internal const int DefaultIMAPPort = 993;
        internal const int DefaultPOPPort = 110;
        internal const int DefaultSMTPPort = 465;

        // 0 is not set, so the default port applies. A port is 1 to 65535, so a value outside that is set to the nearest.
        private static int PortOrDefault(int value, int fallback)
        {
            return 0 == value ? fallback : System.Math.Min(System.Math.Max(value, 1), 65535);
        }

        public int IMAPPortNum { get => imapPortNum; set => imapPortNum = PortOrDefault(value, DefaultIMAPPort); }
        private int imapPortNum = DefaultIMAPPort;
        public int POPPortNum { get => popPortNum; set => popPortNum = PortOrDefault(value, DefaultPOPPort); }
        private int popPortNum = DefaultPOPPort;
        public int SMTPPortNum { get => smtpPortNum; set => smtpPortNum = PortOrDefault(value, DefaultSMTPPort); }
        private int smtpPortNum = DefaultSMTPPort;

        // Whether a send may accept a certificate that fails validation. Off by default. See
        // GPALMail.WithAcceptAnyCertificate.
        public bool AcceptAnyCertificate { get; set; } = false;
        // Internal: as a public MailboxAddress it would be written to the settings file as a whole MimeKit object that
        // cannot be read back.
        internal MailboxAddress FromEmailAddress { get; set; }

        /// <summary>
        /// The address messages are sent from, as text, which is the form a settings file can hold and read back.
        /// Round trips the display name too: "Jane Doe &lt;jane@example.com&gt;" comes back as both.
        /// </summary>
        public string FromAddress
        {
            get
            {
                return FromEmailAddress?.ToString();
            }
            set
            {
                FromEmailAddress = true == string.IsNullOrWhiteSpace(value) ? null : MailboxAddress.Parse(value);
            }
        }
        internal List<MailboxAddress> ToEmailAddresses { get; set; } = new List<MailboxAddress>();
        internal List<MailboxAddress> CcEmailAddresses { get; set; } = new List<MailboxAddress>();
        internal List<MailboxAddress> BccEmailAddresses { get; set; } = new List<MailboxAddress>();
        internal List<string> Attachments { get; set; } = new List<string>();
        internal string BodyText { get; set; }
        internal string BodyHTML { get; set; }
        internal string Subject { get; set; }
        internal List<ReceivedEmail> ReceivedEmails { get; set; } = new List<ReceivedEmail>();

        // Limits on what Receive fetches. Default is the whole mailbox.
        internal bool UnreadOnly { get; set; }
        internal int MaxMessages { get; set; } = int.MaxValue;
        // Internal, so the settings file never holds the username or password; those belong in a credential.
        internal string UserName { get; set; }
        internal string Password { get; set; }
        internal ICredentials Credentials { get; set; }
    }
}

