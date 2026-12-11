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
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;
using static GenerallyPositive.Enums;

namespace GenerallyPositive
{
    /// <summary>
    /// GPAL.Network: talking to a server directly, not over HTTP. Files over SFtp, Ftp and Ftps, a command over SSH,
    /// and the checks a watcher runs: Certificate, Ping and Port. Each property hands back a new object.
    /// </summary>
    public class GPALNetwork
    {
        internal GPALNetwork() { }

        /// <summary>
        /// Files over SFTP, an SSH connection, usually on port 22: download, upload, list and delete.
        /// </summary>
        public IAllowSFtpSettingsAndActions SFtp
        {
            [Component(Description = "Download, upload, list and delete files on a server over SFTP", Submenu = "Services")]
            get => new GPALSFtp();
        }
        /// <summary>
        /// Files over FTP, unencrypted, usually on port 21: download, upload, list and delete.
        /// </summary>
        public IAllowFtpSettingsAndActions Ftp
        {
            [Component(Description = "Download, upload, list and delete files on a server over plain FTP", Submenu = "Services")]
            get => new GPALFtp();
        }
        /// <summary>
        /// Files over FTPS, FTP inside TLS: download, upload, list and delete.
        /// </summary>
        public IAllowFtpsSettingsAndActions Ftps
        {
            [Component(Description = "Download, upload, list and delete files on a server over FTPS", Submenu = "Services")]
            get => new GPALFtps();
        }
        /// <summary>
        /// Runs a command on a server over SSH and hands back what it wrote and its exit code.
        /// </summary>
        public IAllowSSHSettingsAndActions SSH
        {
            [Component(Description = "Run a command on a server over SSH", Submenu = "Services")]
            get => new GPALSSH();
        }
        /// <summary>
        /// Reads the TLS certificate a server offers, usually on port 443: when it expires, who issued it, the names it
        /// covers and whether its chain is trusted.
        /// </summary>
        public IAllowCertificateSettingsAndActions Certificate
        {
            [Component(Description = "Read a server's TLS certificate: expiry, issuer, names and chain", Submenu = "Services")]
            get => new GPALCertificate();
        }
        /// <summary>
        /// Pings a server and says whether it replied and how long the reply took.
        /// </summary>
        public IAllowPingSettingsAndActions Ping
        {
            [Component(Description = "Ping a server and time its reply", Submenu = "Services")]
            get => new GPALPing();
        }
        /// <summary>
        /// Opens a TCP connection to a port on a server and says whether it opened and how long it took.
        /// </summary>
        public IAllowPortSettingsAndActions Port
        {
            [Component(Description = "Check whether a TCP port on a server is open, and time the connection", Submenu = "Services")]
            get => new GPALPort();
        }
    }

    /// <summary>
    /// The certificate a server offered, as <see cref="GPALCertificate.CheckCertificate(out CertificateResult)"/> hands it back.
    /// </summary>
    public class CertificateResult
    {
        /// <summary>The server checked</summary>
        public string Host { get; internal set; }
        /// <summary>The port on it</summary>
        public int Port { get; internal set; }
        /// <summary>Who the certificate was issued to, in full, such as CN=www.example.com, O=Example</summary>
        public string Subject { get; internal set; }
        /// <summary>Who issued it, in full</summary>
        public string Issuer { get; internal set; }
        /// <summary>Who issued it, by its common name, such as R11 or DigiCert Global G2 TLS RSA SHA256 2020 CA1</summary>
        public string IssuerName { get; internal set; }
        /// <summary>The host names and addresses it covers, from its subject alternative names, or its common name when it has none</summary>
        public List<string> Names { get; internal set; }
        /// <summary>When it starts to be valid, local time</summary>
        public DateTime NotBefore { get; internal set; }
        /// <summary>When it expires, local time</summary>
        public DateTime NotAfter { get; internal set; }
        /// <summary>Whole days until it expires, 0 on its last day and below 0 once it has expired</summary>
        public int DaysLeft { get; internal set; }
        /// <summary>True once it has expired</summary>
        public bool Expired { get; internal set; }
        /// <summary>True when it is not valid yet</summary>
        public bool NotYetValid { get; internal set; }
        /// <summary>True when it covers the host name checked</summary>
        public bool NameMatches { get; internal set; }
        /// <summary>True when this machine trusts the chain from it to a root</summary>
        public bool ChainValid { get; internal set; }
        /// <summary>What is wrong with the chain, as Windows names it, such as UntrustedRoot or PartialChain; empty when nothing is</summary>
        public List<string> ChainProblems { get; internal set; }
        /// <summary>The chain by common name, the server's certificate first and the root last</summary>
        public List<string> Chain { get; internal set; }
        /// <summary>True when it was issued by itself</summary>
        public bool SelfSigned { get; internal set; }
        /// <summary>True when it is in date, covers the host and its chain is trusted</summary>
        public bool Valid { get; internal set; }
        /// <summary>Why it is not valid, one line each; empty when it is</summary>
        public List<string> Problems { get; internal set; }
        /// <summary>Its SHA-1 thumbprint, as Windows shows it</summary>
        public string Thumbprint { get; internal set; }
        /// <summary>Its serial number</summary>
        public string SerialNumber { get; internal set; }
        /// <summary>How it is signed, such as sha256RSA</summary>
        public string SignatureAlgorithm { get; internal set; }
        /// <summary>The TLS version the connection used, such as Tls12 or Tls13</summary>
        public string Protocol { get; internal set; }
        /// <summary>When it was checked</summary>
        public DateTime Checked { get; internal set; }
    }

    /// <summary>
    /// The reply to a ping, as <see cref="GPALPing.Ping(out PingResult)"/> hands it back.
    /// </summary>
    public class PingResult
    {
        /// <summary>The server pinged</summary>
        public string Host { get; internal set; }
        /// <summary>The address that replied, null when none did</summary>
        public string Address { get; internal set; }
        /// <summary>True when the server replied</summary>
        public bool Replied { get; internal set; }
        /// <summary>How long the reply took in milliseconds, 0 when there was none</summary>
        public long Milliseconds { get; internal set; }
        /// <summary>What Windows said of the ping, such as Success, TimedOut or DestinationHostUnreachable</summary>
        public string Status { get; internal set; }
        /// <summary>When it was sent</summary>
        public DateTime Checked { get; internal set; }
    }

    /// <summary>
    /// What a port check found, as <see cref="GPALPort.CheckPort(out PortResult)"/> hands it back.
    /// </summary>
    public class PortResult
    {
        /// <summary>The server checked</summary>
        public string Host { get; internal set; }
        /// <summary>The port on it</summary>
        public int Port { get; internal set; }
        /// <summary>True when a connection opened</summary>
        public bool Open { get; internal set; }
        /// <summary>How long the connection took to open, or to fail, in milliseconds</summary>
        public long Milliseconds { get; internal set; }
        /// <summary>Why it did not open, such as ConnectionRefused or TimedOut; null when it opened</summary>
        public string Reason { get; internal set; }
        /// <summary>When it was checked</summary>
        public DateTime Checked { get; internal set; }
    }

    /// <summary>
    /// What Certificate, Ping and Port share: the timeout, and a TCP connection that gives up when it runs out.
    /// </summary>
    /// <typeparam name="TNext">The check's settings and actions interface</typeparam>
    public abstract class GPALCheck<TNext> : GPALHost<TNext> where TNext : class
    {
        private TimeSpan timeout;

        // this object as the check's interface, which every setter returns
        private TNext Next => this as TNext;

        /// <summary>The timeout when none is set</summary>
        protected abstract TimeSpan DefaultTimeout { get; }

        /// <summary>The timeout in milliseconds, the default when none above zero is set</summary>
        protected int TimeoutMilliseconds => (int)Math.Min(int.MaxValue, (TimeSpan.Zero < timeout ? timeout : DefaultTimeout).TotalMilliseconds);

        /// <summary>
        /// How long the server is given to answer before the check gives up. 5 seconds for Ping and Port and 10 for
        /// Certificate when not set.
        /// </summary>
        /// <param name="timeout">How long to wait</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public TNext WithTimeout(TimeSpan timeout)
        {
            this.timeout = timeout;
            return Next;
        }

        /// <summary>True when a socket failure means the host name was not found</summary>
        protected static bool NotFound(Exception failure)
        {
            SocketException socket = failure as SocketException ?? failure?.InnerException as SocketException;

            return null != socket && (SocketError.HostNotFound == socket.SocketErrorCode || SocketError.NoData == socket.SocketErrorCode || SocketError.TryAgain == socket.SocketErrorCode);
        }

        /// <summary>
        /// Opens a TCP connection to the host and port, giving up when the timeout runs out.
        /// </summary>
        /// <param name="milliseconds">How long it took to open, or to fail</param>
        /// <param name="failure">Why it failed, null when it opened or ran out of time</param>
        /// <param name="timedOut">True when the timeout ran out first</param>
        /// <returns>The open connection, or null</returns>
        protected TcpClient Connect(out long milliseconds, out Exception failure, out bool timedOut)
        {
            TcpClient retVal = new TcpClient();
            Stopwatch watch = Stopwatch.StartNew();
            Task connecting = null;

            failure = null;
            timedOut = false;

            try
            {
                connecting = retVal.ConnectAsync(Host, Port);
                timedOut = false == connecting.Wait(TimeoutMilliseconds);
            }
            catch (AggregateException ex)
            {
                failure = ex.InnerException ?? ex;
            }
            catch (Exception ex)
            {
                // a port out of range is refused before any connection is tried
                failure = ex;
            }

            milliseconds = watch.ElapsedMilliseconds;

            if (true == timedOut || null != failure)
            {
                // a connection still being tried fails once the client is closed; its exception is read so it is not
                // left unobserved
                connecting?.ContinueWith(task => task.Exception, TaskContinuationOptions.OnlyOnFaulted);
                retVal.Dispose();
                retVal = null;
            }

            return retVal;
        }

        /// <summary>
        /// Records why a connection did not open: the port is out of range, or the host was not found, did not answer in
        /// time, or refused.
        /// </summary>
        /// <param name="failure">Why it failed, null when it ran out of time</param>
        /// <param name="timedOut">True when the timeout ran out first</param>
        protected void PublishUnreachable(Exception failure, bool timedOut)
        {
            if (true == timedOut)
                Failed(NetworkFailure.Connection, $"[{Host}] did not answer on port [{Port}] within [{TimeoutMilliseconds}] ms", null);
            else if (failure is ArgumentOutOfRangeException)
                Failed(NetworkFailure.Configuration, $"[{Port}] is not a port. Name one from 1 to 65535 with .WithPort()", failure);
            else if (true == NotFound(failure))
                Failed(NetworkFailure.Connection, $"[{Host}] could not be found", failure);
            else
                Failed(NetworkFailure.Connection, $"Could not reach [{Host}] on port [{Port}] over [{ProtocolName}]", failure);
        }
    }

    /// <summary>
    /// Reads the TLS certificate a server offers: when it expires, who issued it, the names it covers and whether this
    /// machine trusts its chain. The connection is made whatever the certificate's state, so an expired or untrusted
    /// one is read and reported rather than refused.
    /// </summary>
    /// <example>
    /// <code>
    /// GPAL.Network.Certificate
    ///     .WithHost("www.example.com")
    ///     .CheckCertificate(out CertificateResult certificate);
    ///
    /// if (14 > certificate?.DaysLeft)
    ///     GPAL.Notify
    ///         .WithWebhook(alerts)
    ///         .Send($"[{certificate.Host}] expires in [{certificate.DaysLeft}] days");
    /// </code>
    /// </example>
    public class GPALCertificate : GPALCheck<IAllowCertificateSettingsAndActions>, IGPALCertificate
    {
        internal GPALCertificate() { }

        /// <summary>HTTPS's own port</summary>
        protected override int DefaultPort => 443;

        /// <summary>For the messages</summary>
        protected override string ProtocolName => "TLS";

        /// <summary>10 seconds</summary>
        protected override TimeSpan DefaultTimeout => TimeSpan.FromSeconds(10);

        /// <summary>The certificate the last check read, null when it read none</summary>
        public CertificateResult LastResult { get; private set; }

        /// <summary>
        /// Returns this instance as <see cref="IGPALCertificate"/>.
        /// </summary>
        /// <returns>This instance</returns>
        public IGPALCertificate ToGPALObject()
        {
            return this;
        }
        /// <summary>
        /// The old name of <see cref="CheckCertificate()"/>.
        /// </summary>
        /// <returns>Fluent interface to continue the workflow</returns>
        [Obsolete("Use CheckCertificate. Check is removed in 2.0.")]
        public IAllowCertificateSettingsAndActions Check()
        {
            return CheckCertificate();
        }
        /// <summary>
        /// The old name of <see cref="CheckCertificate(out CertificateResult)"/>.
        /// </summary>
        /// <param name="certificate">What CheckCertificate hands back</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        [Obsolete("Use CheckCertificate. Check is removed in 2.0.")]
        public IAllowCertificateSettingsAndActions Check(out CertificateResult certificate)
        {
            return CheckCertificate(out certificate);
        }
        /// <summary>
        /// Connects over TLS and reads the certificate the server offers. The result is on <see cref="LastResult"/>.
        /// </summary>
        /// <returns>Fluent interface to continue the workflow</returns>
        public IAllowCertificateSettingsAndActions CheckCertificate()
        {
            return CheckCertificate(out CertificateResult _);
        }
        /// <summary>
        /// Connects over TLS, reads the certificate the server offers and hands it back. It is published, and when it
        /// is not valid, why it is not is published as a warning.
        /// </summary>
        /// <param name="certificate">The certificate, null when none could be read</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public IAllowCertificateSettingsAndActions CheckCertificate(out CertificateResult certificate)
        {
            LastError = null;
            LastResult = null;

            if (true == HasHost())
            {
                TcpClient connection = Connect(out long _, out Exception failure, out bool timedOut);

                if (null == connection)
                    PublishUnreachable(failure, timedOut);
                else
                {
                    try
                    {
                        CertificateResult offered = null;

                        // the handshake itself has no timeout, so the socket's own bounds it
                        connection.ReceiveTimeout = TimeoutMilliseconds;
                        connection.SendTimeout = TimeoutMilliseconds;

                        // every certificate is accepted, so a bad one is read rather than refused; nothing is sent over the connection
                        using (SslStream tls = new SslStream(connection.GetStream(), false, (sender, offer, chain, errors) =>
                        {
                            offered = ReadCertificate(offer, chain, errors);
                            return true;
                        }))
                        {
                            tls.AuthenticateAsClient(Host);

                            if (null == offered)
                                Failed(NetworkFailure.Certificate, $"[{Host}] on port [{Port}] sent no certificate", null);
                            else
                            {
                                offered.Protocol = tls.SslProtocol.ToString();
                                LastResult = offered;

                                GPAL.PublishSimpleEvent(GPALEventType.INFO, $"The certificate for [{Host}] on port [{Port}] expires [{offered.NotAfter:yyyy-MM-dd}], [{offered.DaysLeft}] day(s) left, issued by [{offered.IssuerName}].", this, GPALObjectType.Other);

                                if (false == offered.Valid)
                                    GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"The certificate for [{Host}] on port [{Port}] is not valid: [{string.Join("; ", offered.Problems)}]", this, GPALObjectType.Other);
                            }
                        }
                    }
                    catch (Exception ex) when (ex is AuthenticationException || ex is IOException)
                    {
                        Failed(NetworkFailure.Certificate, $"[{Host}] on port [{Port}] did not complete a TLS handshake", ex);
                    }
                    catch (Exception ex)
                    {
                        Failed(NetworkFailure.Connection, $"Could not read the certificate of [{Host}] on port [{Port}]", ex);
                    }
                    finally
                    {
                        connection.Dispose();
                    }
                }
            }

            certificate = LastResult;
            return this;
        }

        /// <summary>
        /// Reads what the certificate says while the handshake still holds it and its chain.
        /// </summary>
        /// <param name="offer">The certificate the server offered, null when it offered none</param>
        /// <param name="chain">The chain Windows built for it</param>
        /// <param name="errors">What Windows found wrong with it</param>
        /// <returns>What it says, or null when there was none</returns>
        private CertificateResult ReadCertificate(X509Certificate offer, X509Chain chain, SslPolicyErrors errors)
        {
            CertificateResult retVal = null;

            if (null != offer)
                using (X509Certificate2 certificate = new X509Certificate2(offer))
                {
                    DateTime now = DateTime.Now;
                    bool selfSigned = certificate.SubjectName.RawData.SequenceEqual(certificate.IssuerName.RawData);
                    List<string> chainProblems = null == chain ? new List<string>()
                        : chain.ChainStatus.Where(status => X509ChainStatusFlags.NoError != status.Status).Select(status => status.Status.ToString()).Distinct().ToList();
                    List<string> problems = new List<string>();

                    retVal = new CertificateResult
                    {
                        Host = Host,
                        Port = Port,
                        Subject = certificate.Subject,
                        Issuer = certificate.Issuer,
                        IssuerName = certificate.GetNameInfo(X509NameType.SimpleName, true),
                        Names = NamesIn(certificate),
                        NotBefore = certificate.NotBefore,
                        NotAfter = certificate.NotAfter,
                        DaysLeft = (int)Math.Floor((certificate.NotAfter - now).TotalDays),
                        Expired = now > certificate.NotAfter,
                        NotYetValid = now < certificate.NotBefore,
                        NameMatches = SslPolicyErrors.None == (errors & SslPolicyErrors.RemoteCertificateNameMismatch),
                        ChainValid = SslPolicyErrors.None == (errors & SslPolicyErrors.RemoteCertificateChainErrors),
                        ChainProblems = chainProblems,
                        Chain = null == chain ? new List<string>()
                            : chain.ChainElements.Cast<X509ChainElement>().Select(element => element.Certificate.GetNameInfo(X509NameType.SimpleName, false)).ToList(),
                        SelfSigned = selfSigned,
                        Thumbprint = certificate.Thumbprint,
                        SerialNumber = certificate.SerialNumber,
                        SignatureAlgorithm = certificate.SignatureAlgorithm?.FriendlyName,
                        Checked = now,
                        Problems = problems
                    };

                    if (true == retVal.Expired)
                        problems.Add($"expired {retVal.NotAfter:yyyy-MM-dd}");
                    if (true == retVal.NotYetValid)
                        problems.Add($"not valid until {retVal.NotBefore:yyyy-MM-dd}");
                    if (false == retVal.NameMatches)
                        problems.Add($"does not cover {Host}");
                    if (false == retVal.ChainValid)
                        problems.Add(true == selfSigned ? "self-signed and not trusted here" : $"chain not trusted: {(0 == chainProblems.Count ? "unknown" : string.Join(", ", chainProblems))}");

                    retVal.Valid = 0 == problems.Count;
                }

            return retVal;
        }

        /// <summary>
        /// The host names and addresses a certificate covers, read from its subject alternative name extension, or its
        /// common name when it has none. The extension is read byte by byte, since Windows words it in the machine's
        /// language when it formats it.
        /// </summary>
        /// <param name="certificate">The certificate</param>
        /// <returns>The names, empty when it names none</returns>
        private static List<string> NamesIn(X509Certificate2 certificate)
        {
            List<string> retVal = new List<string>();
            X509Extension alternatives = certificate.Extensions.Cast<X509Extension>().FirstOrDefault(extension => "2.5.29.17" == extension.Oid?.Value);
            byte[] der = alternatives?.RawData ?? new byte[0];
            int at = 1;

            // a SEQUENCE of names: [2] a DNS name, [7] an address; the rest are not host names
            if (2 <= der.Length && 0x30 == der[0])
            {
                int end = Math.Min(der.Length, DerLength(der, ref at) + at);

                while (at < end)
                {
                    byte tag = der[at++];
                    int length = DerLength(der, ref at);

                    if (0 > length || at + length > end)
                        at = end;
                    else
                    {
                        if (0x82 == tag)
                            retVal.Add(Encoding.ASCII.GetString(der, at, length));
                        else if (0x87 == tag && (4 == length || 16 == length))
                            retVal.Add(new IPAddress(der.Skip(at).Take(length).ToArray()).ToString());

                        at += length;
                    }
                }
            }

            if (0 == retVal.Count && false == string.IsNullOrEmpty(certificate.GetNameInfo(X509NameType.DnsName, false)))
                retVal.Add(certificate.GetNameInfo(X509NameType.DnsName, false));

            return retVal;
        }

        /// <summary>
        /// Reads a DER length at a position and moves past it.
        /// </summary>
        /// <param name="der">The bytes</param>
        /// <param name="at">Where the length starts; moved past it</param>
        /// <returns>The length, or -1 when the bytes end first or it is too long to be real</returns>
        private static int DerLength(byte[] der, ref int at)
        {
            int retVal = -1;

            if (at < der.Length)
            {
                byte first = der[at++];

                if (0x80 > first)
                    retVal = first;
                else if (0 < (first & 0x7F) && 3 >= (first & 0x7F) && at + (first & 0x7F) <= der.Length)
                {
                    retVal = 0;

                    for (int count = first & 0x7F; 0 < count; count--)
                        retVal = (retVal << 8) | der[at++];
                }
            }

            return retVal;
        }
    }

    /// <summary>
    /// Pings a server once and says whether it replied and how long the reply took. Some servers and firewalls do not
    /// answer pings at all; <see cref="GPALPort"/> checks a server through a port it serves instead.
    /// </summary>
    /// <example>
    /// <code>
    /// GPAL.Network.Ping
    ///     .WithHost("192.168.1.10")
    ///     .WithTimeout(TimeSpan.FromSeconds(2))
    ///     .Ping(out PingResult reply);
    /// </code>
    /// </example>
    public class GPALPing : GPALCheck<IAllowPingSettingsAndActions>, IGPALPing
    {
        internal GPALPing() { }

        /// <summary>A ping has no port</summary>
        protected override int DefaultPort => 0;

        /// <summary>For the messages</summary>
        protected override string ProtocolName => "ping";

        /// <summary>5 seconds</summary>
        protected override TimeSpan DefaultTimeout => TimeSpan.FromSeconds(5);

        /// <summary>The reply to the last ping, null when none was sent</summary>
        public PingResult LastResult { get; private set; }

        /// <summary>
        /// Returns this instance as <see cref="IGPALPing"/>.
        /// </summary>
        /// <returns>This instance</returns>
        public IGPALPing ToGPALObject()
        {
            return this;
        }
        /// <summary>
        /// The old name of <see cref="Ping()"/>.
        /// </summary>
        /// <returns>Fluent interface to continue the workflow</returns>
        [Obsolete("Use Ping. Check is removed in 2.0.")]
        public IAllowPingSettingsAndActions Check()
        {
            return Ping();
        }
        /// <summary>
        /// The old name of <see cref="Ping(out PingResult)"/>.
        /// </summary>
        /// <param name="reply">What Ping hands back</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        [Obsolete("Use Ping. Check is removed in 2.0.")]
        public IAllowPingSettingsAndActions Check(out PingResult reply)
        {
            return Ping(out reply);
        }
        /// <summary>
        /// Pings the server once and waits for its reply. The result is on <see cref="LastResult"/>.
        /// </summary>
        /// <returns>Fluent interface to continue the workflow</returns>
        public IAllowPingSettingsAndActions Ping()
        {
            return Ping(out PingResult _);
        }
        /// <summary>
        /// Pings the server once, waits for its reply and hands it back. A reply is published; no reply is published as
        /// a warning. A host name that cannot be found is a failure, on LastError.
        /// </summary>
        /// <param name="reply">What came back, null when the ping could not be sent</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public IAllowPingSettingsAndActions Ping(out PingResult reply)
        {
            LastError = null;
            LastResult = null;

            if (true == HasHost())
            {
                try
                {
                    using (System.Net.NetworkInformation.Ping ping = new System.Net.NetworkInformation.Ping())
                    {
                        PingReply answer = ping.Send(Host, TimeoutMilliseconds);
                        bool replied = IPStatus.Success == answer.Status;

                        LastResult = new PingResult
                        {
                            Host = Host,
                            Address = true == replied ? answer.Address?.ToString() : null,
                            Replied = replied,
                            Milliseconds = true == replied ? answer.RoundtripTime : 0,
                            Status = answer.Status.ToString(),
                            Checked = DateTime.Now
                        };

                        if (true == replied)
                            GPAL.PublishSimpleEvent(GPALEventType.INFO, $"[{Host}] replied to a ping from [{LastResult.Address}] in [{LastResult.Milliseconds}] ms.", this, GPALObjectType.Other);
                        else
                            GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{Host}] did not reply to a ping: [{LastResult.Status}]", this, GPALObjectType.Other);
                    }
                }
                catch (Exception ex)
                {
                    if (true == NotFound(ex))
                        Failed(NetworkFailure.Connection, $"[{Host}] could not be found", ex);
                    else
                        Failed(NetworkFailure.Connection, $"Could not ping [{Host}]", ex);
                }
            }

            reply = LastResult;
            return this;
        }
    }

    /// <summary>
    /// Opens a TCP connection to a port on a server, closes it, and says whether it opened and how long it took. It
    /// tells whether a database, mail server or remote desktop is taking connections; nothing is sent over it.
    /// </summary>
    /// <example>
    /// <code>
    /// GPAL.Network.Port
    ///     .WithHost("db.example.com")
    ///     .WithPort(1433)
    ///     .CheckPort(out PortResult sql);
    /// </code>
    /// </example>
    public class GPALPort : GPALCheck<IAllowPortSettingsAndActions>, IGPALPort
    {
        internal GPALPort() { }

        /// <summary>None; the port is always named</summary>
        protected override int DefaultPort => 0;

        /// <summary>For the messages</summary>
        protected override string ProtocolName => "TCP";

        /// <summary>5 seconds</summary>
        protected override TimeSpan DefaultTimeout => TimeSpan.FromSeconds(5);

        /// <summary>What the last check found, null when none ran</summary>
        public PortResult LastResult { get; private set; }

        /// <summary>
        /// Returns this instance as <see cref="IGPALPort"/>.
        /// </summary>
        /// <returns>This instance</returns>
        public IGPALPort ToGPALObject()
        {
            return this;
        }
        /// <summary>
        /// The old name of <see cref="CheckPort()"/>.
        /// </summary>
        /// <returns>Fluent interface to continue the workflow</returns>
        [Obsolete("Use CheckPort. Check is removed in 2.0.")]
        public IAllowPortSettingsAndActions Check()
        {
            return CheckPort();
        }
        /// <summary>
        /// The old name of <see cref="CheckPort(out PortResult)"/>.
        /// </summary>
        /// <param name="port">What CheckPort hands back</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        [Obsolete("Use CheckPort. Check is removed in 2.0.")]
        public IAllowPortSettingsAndActions Check(out PortResult port)
        {
            return CheckPort(out port);
        }
        /// <summary>
        /// Opens a TCP connection to the port and closes it. The result is on <see cref="LastResult"/>.
        /// </summary>
        /// <returns>Fluent interface to continue the workflow</returns>
        public IAllowPortSettingsAndActions CheckPort()
        {
            return CheckPort(out PortResult _);
        }
        /// <summary>
        /// Opens a TCP connection to the port, closes it and hands back what it found. An open port is published; one
        /// that refused or did not answer in time is published as a warning. A host name that cannot be found is a
        /// failure, on LastError.
        /// </summary>
        /// <param name="port">What it found, null when the check could not be made</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public IAllowPortSettingsAndActions CheckPort(out PortResult port)
        {
            LastError = null;
            LastResult = null;

            if (true == HasHost())
            {
                if (0 >= Port)
                    Failed(NetworkFailure.Configuration, $"No port to check on [{Host}]. Name one with .WithPort()", null);
                else
                {
                    TcpClient connection = Connect(out long milliseconds, out Exception failure, out bool timedOut);
                    SocketException refused = failure as SocketException;

                    if (null != failure && (null == refused || true == NotFound(failure)))
                        PublishUnreachable(failure, timedOut);
                    else
                    {
                        LastResult = new PortResult
                        {
                            Host = Host,
                            Port = Port,
                            Open = null != connection,
                            Milliseconds = milliseconds,
                            Reason = null != connection ? null : (true == timedOut ? "TimedOut" : refused.SocketErrorCode.ToString()),
                            Checked = DateTime.Now
                        };

                        if (true == LastResult.Open)
                            GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Port [{Port}] on [{Host}] is open, in [{milliseconds}] ms.", this, GPALObjectType.Other);
                        else
                            GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"Port [{Port}] on [{Host}] did not open: [{LastResult.Reason}] after [{milliseconds}] ms", this, GPALObjectType.Other);
                    }

                    connection?.Dispose();
                }
            }

            port = LastResult;
            return this;
        }
    }
}
