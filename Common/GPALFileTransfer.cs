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
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FluentFTP;
using FluentFTP.Exceptions;
using Renci.SshNet;
using Renci.SshNet.Common;
using static GenerallyPositive.Enums;

namespace GenerallyPositive
{
    /// <summary>
    /// A file on an SFTP, FTP or FTPS server, as <see cref="IAllowFileTransferActions{TNext}.List"/> hands it back.
    /// </summary>
    public class RemoteFile
    {
        /// <summary>The file's name, without its folder</summary>
        public string Name { get; internal set; }
        /// <summary>The file's full path on the server</summary>
        public string FullName { get; internal set; }
        /// <summary>Its size in bytes</summary>
        public long Size { get; internal set; }
        /// <summary>When it was last written, as the server reports it</summary>
        public DateTime Modified { get; internal set; }
    }

    /// <summary>
    /// Details of the last failure of a GPAL.Network action, on <see cref="IGPALHost.LastError"/>: SFtp, Ftp, Ftps, SSH,
    /// Certificate, Ping or Port.
    /// </summary>
    public class NetworkError
    {
        /// <summary>Which way the action failed</summary>
        public NetworkFailure Failure { get; internal set; }
        /// <summary>What the failure said</summary>
        public string Message { get; internal set; }
        /// <summary>The server it was talking to</summary>
        public string Server { get; internal set; }
        /// <summary>The port on it, 0 for Ping</summary>
        public int Port { get; internal set; }
        /// <summary>The account it signed in as, null where it had none</summary>
        public string UserName { get; internal set; }
        /// <summary>When it happened</summary>
        public DateTime Occurred { get; internal set; }
        /// <summary>The exception itself, for a caller that wants the stack</summary>
        public Exception Exception { get; internal set; }
    }

    /// <summary>
    /// What a command run over SSH did, as <see cref="GPALSSH.RunCommand(out CommandResult)"/> hands it back.
    /// </summary>
    public class CommandResult
    {
        /// <summary>The server it ran on</summary>
        public string Host { get; internal set; }
        /// <summary>What the command wrote to its output</summary>
        public string Output { get; internal set; }
        /// <summary>What the command wrote to its error output</summary>
        public string Error { get; internal set; }
        /// <summary>Its exit code, null when the server sent none</summary>
        public int? ExitCode { get; internal set; }
        /// <summary>When it ran</summary>
        public DateTime Ran { get; internal set; }
    }

    /// <summary>
    /// The server and port every GPAL.Network object talks to, and the record of its last failure. Each setter returns
    /// the object's own interface, so its own settings stay available after it.
    /// </summary>
    /// <typeparam name="TNext">The object's settings and actions interface</typeparam>
    public abstract class GPALHost<TNext> : IGPALRemote where TNext : class
    {
        private string host;
        private int port;

        /// <summary>The port the object uses when none is set, 0 where there is none</summary>
        protected abstract int DefaultPort { get; }

        /// <summary>SFTP, FTP, FTPS, SSH, TLS, ping or TCP, for the messages</summary>
        protected abstract string ProtocolName { get; }

        /// <summary>The server connected to</summary>
        public string Host => host;
        /// <summary>The port on it, the object's own when none was set</summary>
        public int Port => 0 < port ? port : DefaultPort;
        /// <summary>The last failure, or null when the last action did not fail. Cleared at the start of each action.</summary>
        public NetworkError LastError { get; protected set; }

        // this object as its interface, which every setter returns
        private TNext Next => this as TNext;

        /// <summary>
        /// The server to connect to, by host name or address.
        /// </summary>
        /// <param name="host">The server's host name or address</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public TNext WithHost(string host)
        {
            this.host = host;
            return Next;
        }
        /// <summary>
        /// The port the server listens on. 22 for SFTP and SSH, 21 for FTP and FTPS, 990 for implicit FTPS and 443 for
        /// Certificate when none is set. Port has no port of its own and needs one.
        /// </summary>
        /// <param name="port">The port number</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public TNext WithPort(int port)
        {
            this.port = port;
            return Next;
        }

        /// <summary>The account the failure record names, null where the object signs in as no one</summary>
        protected virtual string SignedInAs => null;

        /// <summary>
        /// Records a failure in <see cref="LastError"/> and publishes it.
        /// </summary>
        /// <param name="failure">Which way it failed</param>
        /// <param name="message">What to publish, which is also what LastError carries</param>
        /// <param name="ex">The exception behind it, null where there was none</param>
        protected void Failed(NetworkFailure failure, string message, Exception ex)
        {
            LastError = new NetworkError
            {
                Failure = failure,
                Message = message,
                Server = Host,
                Port = Port,
                UserName = SignedInAs,
                Occurred = DateTime.Now,
                Exception = ex
            };

            GPAL.PublishSimpleEvent(null == ex ? GPALEventType.ERROR : GPALEventType.EXCEPTION, message, this, GPALObjectType.Other, ex);
        }

        /// <summary>
        /// True when a server is named; otherwise records the failure.
        /// </summary>
        /// <returns>True when there is a server to connect to</returns>
        protected bool HasHost()
        {
            bool retVal = false == string.IsNullOrWhiteSpace(host);

            if (false == retVal)
                Failed(NetworkFailure.Configuration, $"No server to connect to over [{ProtocolName}]. Name one with .WithHost()", null);

            return retVal;
        }
    }

    /// <summary>
    /// The sign-in every SFTP, FTP, FTPS and SSH connection has, on top of its server and port.
    /// </summary>
    /// <typeparam name="TNext">The protocol's settings and actions interface</typeparam>
    public abstract class GPALRemote<TNext> : GPALHost<TNext> where TNext : class
    {
        private ICredentials credentials;
        private string userName;
        private string password;

        // this object as the protocol's interface, which every setter returns
        private TNext Next => this as TNext;

        /// <summary>
        /// The credential to sign in with. Its username and password win over <see cref="WithUserName"/> and
        /// <see cref="WithPassword"/>.
        /// </summary>
        /// <param name="credentials">The credential to sign in with</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public TNext WithCredentials(ICredentials credentials)
        {
            this.credentials = credentials;
            return Next;
        }
        /// <summary>
        /// The account name to sign in with.
        /// </summary>
        /// <param name="userName">The account name</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public TNext WithUserName(string userName)
        {
            this.userName = userName;
            return Next;
        }
        /// <summary>
        /// The password to sign in with. A private key that has a passphrase is opened with it too.
        /// </summary>
        /// <param name="password">The password</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public TNext WithPassword(string password)
        {
            this.password = password;
            return Next;
        }

        /// <summary>The credential's username when there is one, otherwise the one set by hand</summary>
        protected string ResolvedUserName => null != credentials ? ((Credentials)credentials).Username : userName;
        /// <summary>The credential's password when there is one, otherwise the one set by hand</summary>
        protected string ResolvedPassword => null != credentials ? ((Credentials)credentials).Password : password;

        /// <summary>The account it signs in as, for the failure record</summary>
        protected override string SignedInAs => ResolvedUserName;
    }

    /// <summary>
    /// The host key check and private key sign-in SFTP and SSH share.
    /// </summary>
    internal class SshKeys
    {
        /// <summary>The private key file to sign in with, null for none</summary>
        internal GPALFile PrivateKey { get; set; }
        /// <summary>The fingerprint the server's host key must have, null to accept any and publish it</summary>
        internal string Expected { get; set; }
        /// <summary>The fingerprint of the host key the server offered on the last connection</summary>
        internal string Offered { get; private set; }
        /// <summary>True when the last connection was refused because the host key did not match</summary>
        internal bool Refused { get; private set; }

        /// <summary>
        /// The connection details, with the private key and the password as the ways to sign in. A key with a
        /// passphrase is opened with the password.
        /// </summary>
        /// <param name="host">The server</param>
        /// <param name="port">The port on it</param>
        /// <param name="userName">The account to sign in as</param>
        /// <param name="password">The password, and the key's passphrase</param>
        /// <returns>The connection details</returns>
        internal ConnectionInfo ConnectionFor(string host, int port, string userName, string password)
        {
            string user = userName ?? string.Empty;
            string keyPath = PrivateKey?.Filename;

            Release();

            if (false == string.IsNullOrEmpty(keyPath))
            {
                keyFile = true == string.IsNullOrEmpty(password) ? new PrivateKeyFile(keyPath) : new PrivateKeyFile(keyPath, password);
                made.Add(new PrivateKeyAuthenticationMethod(user, keyFile));
            }

            if (false == string.IsNullOrEmpty(password))
            {
                // many servers take a password only through keyboard-interactive, answering each prompt with it
                KeyboardInteractiveAuthenticationMethod interactive = new KeyboardInteractiveAuthenticationMethod(user);

                interactive.AuthenticationPrompt += (sender, e) =>
                {
                    foreach (AuthenticationPrompt prompt in e.Prompts)
                        prompt.Response = password;
                };

                made.Add(new PasswordAuthenticationMethod(user, password));
                made.Add(interactive);
            }

            // a server that lets the account in with no password or key
            if (0 == made.Count)
                made.Add(new NoneAuthenticationMethod(user));

            return new ConnectionInfo(host, port, user, made.ToArray());
        }

        // the sign-in methods and key file the last ConnectionFor made; the client does not dispose them
        private readonly List<AuthenticationMethod> made = new List<AuthenticationMethod>();
        private PrivateKeyFile keyFile;

        /// <summary>
        /// Disposes the sign-in methods and key file the last connection used.
        /// </summary>
        internal void Release()
        {
            foreach (AuthenticationMethod method in made)
                (method as IDisposable)?.Dispose();

            made.Clear();
            keyFile?.Dispose();
            keyFile = null;
        }

        /// <summary>
        /// The connection details, or null with the failure recorded when the private key cannot be opened.
        /// </summary>
        /// <param name="host">The server</param>
        /// <param name="port">The port on it</param>
        /// <param name="userName">The account to sign in as</param>
        /// <param name="password">The password, and the key's passphrase</param>
        /// <param name="protocol">SFTP or SSH, for the message</param>
        /// <param name="failed">Records the failure</param>
        /// <returns>The connection details, or null</returns>
        internal ConnectionInfo TryConnectionFor(string host, int port, string userName, string password, string protocol, Action<NetworkFailure, string, Exception> failed)
        {
            ConnectionInfo retVal = null;

            try
            {
                retVal = ConnectionFor(host, port, userName, password);
            }
            catch (Exception ex)
            {
                Release();
                failed(NetworkFailure.Configuration, false == string.IsNullOrEmpty(PrivateKey?.Filename)
                    ? $"The private key [{PrivateKey.Filename}] could not be opened for [{host}] over [{protocol}], or the host or port is not valid. A key with a passphrase needs it set with .WithPassword()"
                    : $"The host [{host}] or port [{port}] is not valid for [{protocol}]", ex);
            }

            return retVal;
        }

        /// <summary>
        /// Checks the host key the server offers. With no fingerprint expected the key is accepted and its fingerprint
        /// published, so it can be pinned with WithHostKeyFingerprint.
        /// </summary>
        /// <param name="client">The client about to connect</param>
        /// <param name="host">The server, for the message</param>
        /// <param name="protocol">SFTP or SSH, for the message</param>
        /// <param name="owner">The GPAL object the event is published for</param>
        internal void VerifyHostKey(BaseClient client, string host, string protocol, object owner)
        {
            Offered = null;
            Refused = false;

            client.HostKeyReceived += (sender, e) =>
            {
                Offered = "SHA256:" + e.FingerPrintSHA256;

                if (true == string.IsNullOrWhiteSpace(Expected))
                {
                    e.CanTrust = true;

                    GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"[{host}] offered host key [{Offered}] over [{protocol}], accepted because no fingerprint is set. .WithHostKeyFingerprint() with it refuses any other key.", owner, GPALObjectType.Other);
                }
                else
                {
                    // ssh-keygen shows SHA256:<base64 without padding>; the prefix and padding are left off both sides
                    e.CanTrust = string.Equals(NormalizeFingerprint(Expected), NormalizeFingerprint(Offered), StringComparison.Ordinal);
                    Refused = false == e.CanTrust;
                }
            };
        }

        /// <summary>A fingerprint without its SHA256: prefix and base64 padding</summary>
        private static string NormalizeFingerprint(string fingerprint)
        {
            string retVal = fingerprint.Trim();

            if (true == retVal.StartsWith("SHA256:", StringComparison.OrdinalIgnoreCase))
                retVal = retVal.Substring("SHA256:".Length);

            return retVal.TrimEnd('=');
        }
    }

    /// <summary>
    /// What SFTP, FTP and FTPS share: the remote folder, the file pattern, and Download, Upload, List and Delete, each
    /// on a connection of its own. A protocol supplies how to connect and how to move one file.
    /// </summary>
    /// <typeparam name="TNext">The protocol's settings and actions interface</typeparam>
    public abstract class GPALFileTransfer<TNext> : GPALRemote<TNext> where TNext : class
    {
        private string remoteDirectory;
        private string filePattern;
        private bool deleteAfterDownload;

        // this object as the protocol's interface, which every setter and action returns
        private TNext Next => this as TNext;

        /// <summary>
        /// The folder on the server to list, download from, upload to and delete in. The folder the server starts in
        /// when not set.
        /// </summary>
        /// <param name="remoteDirectory">The folder on the server</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public TNext WithRemoteDirectory(string remoteDirectory)
        {
            this.remoteDirectory = remoteDirectory;
            return Next;
        }
        /// <summary>
        /// Which files Download and List take, by name with * and ?, such as *.csv. Every file when not set.
        /// </summary>
        /// <param name="filePattern">The name pattern</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public TNext WithFilePattern(string filePattern)
        {
            this.filePattern = filePattern;
            return Next;
        }
        /// <summary>
        /// Deletes each file from the server once it has been downloaded.
        /// </summary>
        /// <param name="deleteAfterDownload">True to delete what was downloaded</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public TNext WithDeleteAfterDownload(bool deleteAfterDownload)
        {
            this.deleteAfterDownload = deleteAfterDownload;
            return Next;
        }

        /// <summary>Connects and signs in; records the failure and answers false when it cannot</summary>
        protected abstract bool OpenConnection();
        /// <summary>Disconnects</summary>
        protected abstract void CloseConnection();
        /// <summary>The files, not folders, in a folder on the server; an empty folder name is the starting folder</summary>
        protected abstract List<RemoteFile> FilesIn(string folder);
        /// <summary>Copies one file from the server, replacing a local file of the same name</summary>
        protected abstract void DownloadFile(string remotePath, string localPath);
        /// <summary>Copies one file to the server, replacing a file there of the same name</summary>
        protected abstract void UploadFile(string localPath, string remotePath);
        /// <summary>Deletes one file on the server</summary>
        protected abstract void DeleteRemoteFile(string remotePath);

        // creates the local folder when it is not there; the exception when it cannot be, otherwise null
        private static Exception FolderFailure(string folder, out Exception failure)
        {
            failure = null;

            try
            {
                Directory.CreateDirectory(folder);
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            return failure;
        }

        // a name in the remote folder, or as given when no folder is set
        private string RemotePath(string name) => true == string.IsNullOrEmpty(remoteDirectory) ? name : remoteDirectory.TrimEnd('/') + "/" + name;

        // the folder for messages, the server's starting folder when none is set
        private string FolderName => true == string.IsNullOrEmpty(remoteDirectory) ? "the starting folder" : remoteDirectory;

        // the files whose names match the pattern, * any run of characters and ? any one, ignoring case
        private List<RemoteFile> MatchingPattern(List<RemoteFile> files)
        {
            List<RemoteFile> retVal = files;

            if (false == string.IsNullOrEmpty(filePattern))
            {
                Regex pattern = new Regex("^" + Regex.Escape(filePattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", RegexOptions.IgnoreCase);

                retVal = files.Where(file => true == pattern.IsMatch(file.Name)).ToList();
            }

            return retVal;
        }

        /// <summary>
        /// Downloads the files in the remote folder that match the file pattern into a local folder, created when it
        /// is not there. A local file of the same name is replaced. A file that fails is reported and the rest go on.
        /// </summary>
        /// <param name="localFolder">The folder to download into</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public TNext Download(GPALFile localFolder)
        {
            string folder = localFolder?.Filename;
            int downloaded = 0;

            LastError = null;

            if (true == string.IsNullOrEmpty(folder))
                Failed(NetworkFailure.Configuration, $"No local folder to download into over [{ProtocolName}]", null);
            else if (null != FolderFailure(folder, out Exception folderFailure))
                Failed(NetworkFailure.Configuration, $"The local folder [{folder}] for [{ProtocolName}] could not be created", folderFailure);
            else if (true == HasHost() && true == OpenConnection())
            {
                try
                {
                    foreach (RemoteFile file in MatchingPattern(FilesIn(remoteDirectory)))
                    {
                        // the name only, so a name the server sends with a path in it cannot write outside the folder
                        string localPath = Path.Combine(folder, Path.GetFileName(file.Name.Replace('/', '\\')));
                        string partPath = localPath + ".part";
                        bool got = false;

                        try
                        {
                            // into a part file first, so a failed transfer leaves an existing file of that name as it was
                            DownloadFile(file.FullName, partPath);

                            // one step, so a failure leaves either the old file or the new one, never neither
                            if (true == File.Exists(localPath))
                                File.Replace(partPath, localPath, null);
                            else
                                File.Move(partPath, localPath);
                            got = true;
                            downloaded++;

                            if (true == deleteAfterDownload)
                                DeleteRemoteFile(file.FullName);
                        }
                        catch (Exception ex)
                        {
                            try
                            {
                                if (true == File.Exists(partPath))
                                    File.Delete(partPath);
                            }
                            catch (Exception)
                            {
                                // a part file that cannot be removed is left; the failure below is the one to report
                            }

                            Failed(NetworkFailure.Transfer, true == got ? $"[{file.FullName}] on [{Host}] over [{ProtocolName}] was downloaded but not deleted" : $"[{file.FullName}] on [{Host}] over [{ProtocolName}] was not downloaded", ex);
                        }
                    }

                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Downloaded [{downloaded}] file(s) over [{ProtocolName}] from [{FolderName}] on [{Host}] to [{folder}].", this, GPALObjectType.Other);
                }
                catch (Exception ex)
                {
                    Failed(NetworkFailure.Transfer, $"Could not list [{FolderName}] on [{Host}] over [{ProtocolName}]", ex);
                }
                finally
                {
                    CloseConnection();
                }
            }

            return Next;
        }

        /// <summary>
        /// Uploads the files into the remote folder. A file there of the same name is replaced. A file that fails is
        /// reported and the rest go on.
        /// </summary>
        /// <param name="files">The file or files to upload</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public TNext Upload(GPALFile files)
        {
            int uploaded = 0;

            LastError = null;

            if (0 == (files?.Filenames.Count ?? 0))
                Failed(NetworkFailure.Configuration, $"No files to upload over [{ProtocolName}]", null);
            else if (true == HasHost() && true == OpenConnection())
            {
                try
                {
                    foreach (string localPath in files.Filenames)
                        if (false == File.Exists(localPath))
                            GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"Nothing to upload over [{ProtocolName}] at [{localPath}]", this, GPALObjectType.Other);
                        else
                            try
                            {
                                UploadFile(localPath, RemotePath(Path.GetFileName(localPath)));
                                uploaded++;
                            }
                            catch (Exception ex)
                            {
                                Failed(NetworkFailure.Transfer, $"[{localPath}] was not uploaded to [{Host}] over [{ProtocolName}]", ex);
                            }

                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Uploaded [{uploaded}] file(s) over [{ProtocolName}] to [{FolderName}] on [{Host}].", this, GPALObjectType.Other);
                }
                finally
                {
                    CloseConnection();
                }
            }

            return Next;
        }

        /// <summary>
        /// Lists the files in the remote folder that match the file pattern. Folders are left out.
        /// </summary>
        /// <param name="remoteFiles">The files found, empty when none were or the server could not be listed</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public TNext List(out List<RemoteFile> remoteFiles)
        {
            remoteFiles = new List<RemoteFile>();
            LastError = null;

            if (true == HasHost() && true == OpenConnection())
            {
                try
                {
                    remoteFiles = MatchingPattern(FilesIn(remoteDirectory));

                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Listed [{remoteFiles.Count}] file(s) over [{ProtocolName}] in [{FolderName}] on [{Host}].", this, GPALObjectType.Other);
                }
                catch (Exception ex)
                {
                    Failed(NetworkFailure.Transfer, $"Could not list [{FolderName}] on [{Host}] over [{ProtocolName}]", ex);
                }
                finally
                {
                    CloseConnection();
                }
            }

            return Next;
        }

        /// <summary>
        /// Deletes a file from the remote folder, by name.
        /// </summary>
        /// <param name="remoteName">The file's name</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public TNext Delete(string remoteName)
        {
            LastError = null;

            if (true == string.IsNullOrEmpty(remoteName))
                Failed(NetworkFailure.Configuration, $"No file named to delete over [{ProtocolName}]", null);
            else if (true == HasHost() && true == OpenConnection())
            {
                try
                {
                    DeleteRemoteFile(RemotePath(remoteName));

                    GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Deleted [{RemotePath(remoteName)}] on [{Host}] over [{ProtocolName}].", this, GPALObjectType.Other);
                }
                catch (Exception ex)
                {
                    Failed(NetworkFailure.Transfer, $"[{RemotePath(remoteName)}] on [{Host}] over [{ProtocolName}] was not deleted", ex);
                }
                finally
                {
                    CloseConnection();
                }
            }

            return Next;
        }
    }

    /// <summary>
    /// SFTP: files over an SSH connection, usually on port 22.
    /// </summary>
    /// <example>
    /// <code>
    /// GPAL.Network.SFtp
    ///     .WithHost("files.example.com")
    ///     .WithCredentials(credentials)
    ///     .WithHostKeyFingerprint("SHA256:...")
    ///     .WithRemoteDirectory("/outbound")
    ///     .WithFilePattern("*.csv")
    ///     .Download((GPALFile)@"C:\work\inbound");
    /// </code>
    /// </example>
    public class GPALSFtp : GPALFileTransfer<IAllowSFtpSettingsAndActions>, IGPALSFtp
    {
        private readonly SshKeys keys = new SshKeys();
        private SftpClient client;

        internal GPALSFtp() { }

        /// <summary>SFTP's own port</summary>
        protected override int DefaultPort => 22;

        /// <summary>For the messages</summary>
        protected override string ProtocolName => "SFTP";

        /// <summary>The fingerprint of the host key the server offered on the last connection</summary>
        public string HostKeyFingerprint => keys.Offered;

        /// <summary>
        /// Returns this instance as <see cref="IGPALSFtp"/>.
        /// </summary>
        /// <returns>This instance</returns>
        public IGPALSFtp ToGPALObject()
        {
            return this;
        }
        /// <summary>
        /// A private key file to sign in with, as well as or instead of a password. A key with a passphrase is opened
        /// with the password.
        /// </summary>
        /// <param name="privateKeyFile">The key file</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public IAllowSFtpSettingsAndActions WithPrivateKey(GPALFile privateKeyFile)
        {
            keys.PrivateKey = privateKeyFile;
            return this;
        }
        /// <summary>
        /// The server's host key fingerprint, SHA256:..., as ssh-keygen -l shows it. A server that offers another key
        /// is refused. When not set, any key is accepted and its fingerprint is published so it can be pinned here.
        /// </summary>
        /// <param name="fingerprint">The fingerprint</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public IAllowSFtpSettingsAndActions WithHostKeyFingerprint(string fingerprint)
        {
            keys.Expected = fingerprint;
            return this;
        }

        /// <summary>Connects and signs in; records the failure and answers false when it cannot</summary>
        protected override bool OpenConnection()
        {
            bool retVal = false;

            ConnectionInfo connection = keys.TryConnectionFor(Host, Port, ResolvedUserName, ResolvedPassword, ProtocolName, Failed);

            if (null != connection)
            {
                try
                {
                    client = new SftpClient(connection);
                    keys.VerifyHostKey(client, Host, ProtocolName, this);
                    client.Connect();
                    retVal = true;
                }
                catch (SshAuthenticationException ex)
                {
                    Failed(NetworkFailure.Authentication, $"[{Host}] refused the [{ProtocolName}] login for [{ResolvedUserName}]", ex);
                }
                catch (Exception ex)
                {
                    if (true == keys.Refused)
                        Failed(NetworkFailure.HostKey, $"[{Host}] offered host key [{keys.Offered}] over [{ProtocolName}], which is not the one set with .WithHostKeyFingerprint()", ex);
                    else
                        Failed(NetworkFailure.Connection, $"Could not reach [{Host}] on port [{Port}] over [{ProtocolName}]", ex);
                }
            }

            if (false == retVal)
                CloseConnection();

            return retVal;
        }
        /// <summary>Disconnects</summary>
        protected override void CloseConnection()
        {
            client?.Dispose();
            client = null;
            keys.Release();
        }
        /// <summary>The files, not folders, in a folder on the server</summary>
        protected override List<RemoteFile> FilesIn(string folder)
        {
            return client.ListDirectory(true == string.IsNullOrEmpty(folder) ? "." : folder)
                .Where(file => true == file.IsRegularFile)
                .Select(file => new RemoteFile { Name = file.Name, FullName = file.FullName, Size = file.Length, Modified = file.LastWriteTime })
                .ToList();
        }
        /// <summary>Copies one file from the server</summary>
        protected override void DownloadFile(string remotePath, string localPath)
        {
            using (FileStream local = File.Create(localPath))
                client.DownloadFile(remotePath, local);
        }
        /// <summary>Copies one file to the server</summary>
        protected override void UploadFile(string localPath, string remotePath)
        {
            using (FileStream local = File.OpenRead(localPath))
                client.UploadFile(local, remotePath, true);
        }
        /// <summary>Deletes one file on the server</summary>
        protected override void DeleteRemoteFile(string remotePath)
        {
            client.DeleteFile(remotePath);
        }
    }

    /// <summary>
    /// What FTP and FTPS share: the FluentFTP connection, passive or active mode, and for FTPS the TLS settings.
    /// </summary>
    /// <typeparam name="TNext">The protocol's settings and actions interface</typeparam>
    public abstract class GPALFtpBase<TNext> : GPALFileTransfer<TNext> where TNext : class
    {
        private bool passiveMode = true;
        private FtpClient client;

        /// <summary>FTPS only: connect without validating the certificate</summary>
        protected bool acceptAnyCertificate;
        /// <summary>FTPS only: TLS from the first byte</summary>
        protected bool implicitTls;

        // this object as the protocol's interface, which every setter returns
        private TNext Next => this as TNext;

        /// <summary>True for FTPS, false for plain FTP</summary>
        protected abstract bool Secure { get; }

        /// <summary>21, or 990 for implicit FTPS</summary>
        protected override int DefaultPort => true == Secure && true == implicitTls ? 990 : 21;

        /// <summary>
        /// Passive mode, where the client opens the data connection, which is the default and what firewalls allow.
        /// False for active mode.
        /// </summary>
        /// <param name="passiveMode">True for passive, false for active</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public TNext WithPassiveMode(bool passiveMode)
        {
            this.passiveMode = passiveMode;
            return Next;
        }

        /// <summary>Connects and signs in; records the failure and answers false when it cannot</summary>
        protected override bool OpenConnection()
        {
            bool retVal = false;

            try
            {
                client = new FtpClient(Host);
                client.Port = Port;

                // no account given leaves FluentFTP's anonymous login
                if (false == string.IsNullOrEmpty(ResolvedUserName))
                    client.Credentials = new System.Net.NetworkCredential(ResolvedUserName, ResolvedPassword);

                client.Config.EncryptionMode = false == Secure ? FtpEncryptionMode.None : (true == implicitTls ? FtpEncryptionMode.Implicit : FtpEncryptionMode.Explicit);
                client.Config.DataConnectionType = true == passiveMode ? FtpDataConnectionType.AutoPassive : FtpDataConnectionType.AutoActive;
                client.Config.ValidateAnyCertificate = acceptAnyCertificate;

                client.Connect();
                retVal = true;
            }
            catch (FtpAuthenticationException ex)
            {
                Failed(NetworkFailure.Authentication, $"[{Host}] refused the [{ProtocolName}] login for [{ResolvedUserName}]", ex);
            }
            catch (FtpInvalidCertificateException ex)
            {
                Failed(NetworkFailure.Certificate, $"[{Host}] on port [{Port}] offered a [{ProtocolName}] certificate this machine will not accept. .WithAcceptAnyCertificate(true) connects anyway", ex);
            }
            catch (System.Security.Authentication.AuthenticationException ex)
            {
                Failed(NetworkFailure.Certificate, $"[{Host}] on port [{Port}] offered a [{ProtocolName}] certificate this machine will not accept. .WithAcceptAnyCertificate(true) connects anyway", ex);
            }
            catch (Exception ex)
            {
                Failed(NetworkFailure.Connection, $"Could not reach [{Host}] on port [{Port}] over [{ProtocolName}]", ex);
            }

            if (false == retVal)
                CloseConnection();

            return retVal;
        }
        /// <summary>Disconnects</summary>
        protected override void CloseConnection()
        {
            client?.Dispose();
            client = null;
        }
        /// <summary>The files, not folders, in a folder on the server</summary>
        protected override List<RemoteFile> FilesIn(string folder)
        {
            return client.GetListing(true == string.IsNullOrEmpty(folder) ? string.Empty : folder)
                .Where(item => FtpObjectType.File == item.Type)
                .Select(item => new RemoteFile { Name = item.Name, FullName = item.FullName, Size = item.Size, Modified = item.Modified })
                .ToList();
        }
        /// <summary>Copies one file from the server</summary>
        protected override void DownloadFile(string remotePath, string localPath)
        {
            if (FtpStatus.Failed == client.DownloadFile(localPath, remotePath, FtpLocalExists.Overwrite))
                throw new IOException($"The server did not send [{remotePath}]");
        }
        /// <summary>Copies one file to the server</summary>
        protected override void UploadFile(string localPath, string remotePath)
        {
            if (FtpStatus.Failed == client.UploadFile(localPath, remotePath, FtpRemoteExists.Overwrite))
                throw new IOException($"The server did not take [{remotePath}]");
        }
        /// <summary>Deletes one file on the server</summary>
        protected override void DeleteRemoteFile(string remotePath)
        {
            client.DeleteFile(remotePath);
        }
    }

    /// <summary>
    /// FTP: files over the original, unencrypted protocol, usually on port 21. The password and the files cross the
    /// network as plain text; use <see cref="GPALFtps"/> or <see cref="GPALSFtp"/> where the server offers either.
    /// </summary>
    /// <example>
    /// <code>
    /// GPAL.Network.Ftp
    ///     .WithHost("ftp.example.com")
    ///     .WithCredentials(credentials)
    ///     .WithRemoteDirectory("/drop")
    ///     .Upload((GPALFile)@"C:\work\outbound\*.csv");
    /// </code>
    /// </example>
    public class GPALFtp : GPALFtpBase<IAllowFtpSettingsAndActions>, IGPALFtp
    {
        internal GPALFtp() { }

        /// <summary>Plain FTP</summary>
        protected override bool Secure => false;

        /// <summary>For the messages</summary>
        protected override string ProtocolName => "FTP";

        /// <summary>
        /// Returns this instance as <see cref="IGPALFtp"/>.
        /// </summary>
        /// <returns>This instance</returns>
        public IGPALFtp ToGPALObject()
        {
            return this;
        }
    }

    /// <summary>
    /// FTPS: FTP inside TLS. Explicit TLS on port 21 by default; implicit TLS, usually on port 990, with
    /// WithImplicitTls(true).
    /// </summary>
    /// <example>
    /// <code>
    /// GPAL.Network.Ftps
    ///     .WithHost("ftp.example.com")
    ///     .WithCredentials(credentials)
    ///     .WithRemoteDirectory("/outbound")
    ///     .List(out List&lt;RemoteFile&gt; waiting);
    /// </code>
    /// </example>
    public class GPALFtps : GPALFtpBase<IAllowFtpsSettingsAndActions>, IGPALFtps
    {
        internal GPALFtps() { }

        /// <summary>FTP inside TLS</summary>
        protected override bool Secure => true;

        /// <summary>For the messages</summary>
        protected override string ProtocolName => "FTPS";

        /// <summary>
        /// Connects even when the server's certificate cannot be validated. Off by default; nothing then checks who is
        /// on the other end.
        /// </summary>
        /// <param name="acceptAnyCertificate">True to connect without checking the certificate</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public IAllowFtpsSettingsAndActions WithAcceptAnyCertificate(bool acceptAnyCertificate)
        {
            this.acceptAnyCertificate = acceptAnyCertificate;
            return this;
        }
        /// <summary>
        /// Implicit TLS, encrypted from the first byte, usually on port 990. False for explicit TLS, the default, which
        /// starts plain on port 21 and upgrades.
        /// </summary>
        /// <param name="implicitTls">True for implicit TLS</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public IAllowFtpsSettingsAndActions WithImplicitTls(bool implicitTls)
        {
            this.implicitTls = implicitTls;
            return this;
        }

        /// <summary>
        /// Returns this instance as <see cref="IGPALFtps"/>.
        /// </summary>
        /// <returns>This instance</returns>
        public IGPALFtps ToGPALObject()
        {
            return this;
        }
    }

    /// <summary>
    /// SSH: runs a command on a server and hands back what it wrote and its exit code. Signs in and checks the host
    /// key as <see cref="GPALSFtp"/> does.
    /// </summary>
    /// <example>
    /// <code>
    /// GPAL.Network.SSH
    ///     .WithHost("server.example.com")
    ///     .WithCredentials(credentials)
    ///     .WithCommand("df -h")
    ///     .RunCommand(out CommandResult diskSpace);
    /// </code>
    /// </example>
    public class GPALSSH : GPALRemote<IAllowSSHSettingsAndActions>, IGPALSSH
    {
        private readonly SshKeys keys = new SshKeys();
        private string command;

        internal GPALSSH() { }

        /// <summary>SSH's own port</summary>
        protected override int DefaultPort => 22;

        /// <summary>For the messages</summary>
        protected override string ProtocolName => "SSH";

        /// <summary>The fingerprint of the host key the server offered on the last connection</summary>
        public string HostKeyFingerprint => keys.Offered;

        /// <summary>
        /// Returns this instance as <see cref="IGPALSSH"/>.
        /// </summary>
        /// <returns>This instance</returns>
        public IGPALSSH ToGPALObject()
        {
            return this;
        }
        /// <summary>
        /// A private key file to sign in with, as well as or instead of a password. A key with a passphrase is opened
        /// with the password.
        /// </summary>
        /// <param name="privateKeyFile">The key file</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public IAllowSSHSettingsAndActions WithPrivateKey(GPALFile privateKeyFile)
        {
            keys.PrivateKey = privateKeyFile;
            return this;
        }
        /// <summary>
        /// The server's host key fingerprint, SHA256:..., as ssh-keygen -l shows it. A server that offers another key
        /// is refused. When not set, any key is accepted and its fingerprint is published so it can be pinned here.
        /// </summary>
        /// <param name="fingerprint">The fingerprint</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public IAllowSSHSettingsAndActions WithHostKeyFingerprint(string fingerprint)
        {
            keys.Expected = fingerprint;
            return this;
        }
        /// <summary>
        /// The command <see cref="RunCommand(out CommandResult)"/> runs on the server.
        /// </summary>
        /// <param name="command">The command line</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public IAllowSSHSettingsAndActions WithCommand(string command)
        {
            this.command = command;
            return this;
        }
        /// <summary>The exit code of the last command, null when it did not run or the server sent none. Kept for 1.x; use RunCommand(out CommandResult). Removed in 2.0.</summary>
        [Obsolete("Use RunCommand(out CommandResult). Removed in 2.0.")]
        public int? LastExitCode { get; private set; }

        /// <summary>Kept for 1.x; use RunCommand(out CommandResult). Removed in 2.0.</summary>
        [Obsolete("Use RunCommand(out CommandResult). Removed in 2.0.")]
        public IAllowSSHSettingsAndActions RunCommand()
        {
            return RunCommand(out CommandResult _);
        }

        /// <summary>Kept for 1.x; use RunCommand(out CommandResult). Removed in 2.0.</summary>
        [Obsolete("Use RunCommand(out CommandResult). Removed in 2.0.")]
        public IAllowSSHSettingsAndActions RunCommand(out string output)
        {
            RunCommand(out CommandResult ran);
            output = ran?.Output;
            return this;
        }

        /// <summary>
        /// Runs the command on the server and hands back what it wrote to its output and its error output, and its exit
        /// code. A code other than 0 is published as a warning with what it wrote to its error output.
        /// </summary>
        /// <param name="result">What the command did, null when it did not run</param>
        /// <returns>Fluent interface to continue the workflow</returns>
        public IAllowSSHSettingsAndActions RunCommand(out CommandResult result)
        {
            result = null;
            LastError = null;
#pragma warning disable CS0618 // the obsolete LastExitCode starts each command empty
            LastExitCode = null;
#pragma warning restore CS0618

            if (true == string.IsNullOrWhiteSpace(command))
                Failed(NetworkFailure.Configuration, $"No command to run over [{ProtocolName}]. Name one with .WithCommand()", null);
            else if (true == HasHost())
            {
                SshClient client = null;
                ConnectionInfo connection = keys.TryConnectionFor(Host, Port, ResolvedUserName, ResolvedPassword, ProtocolName, Failed);

                // the command line is left out of the events, since it can carry a secret
                if (null != connection)
                {
                    try
                    {
                        client = new SshClient(connection);
                        keys.VerifyHostKey(client, Host, ProtocolName, this);
                        client.Connect();

                        using (SshCommand ran = client.RunCommand(command))
                        {
                            int? exitCode = ran.ExitStatus;
                            result = new CommandResult
                            {
                                Host = Host,
                                Output = ran.Result,
                                Error = ran.Error,
                                ExitCode = exitCode,
                                Ran = DateTime.Now
                            };

                            GPAL.PublishSimpleEvent(GPALEventType.INFO, $"Ran the command on [{Host}] over [{ProtocolName}], exit code [{(null == exitCode ? "none sent" : exitCode.ToString())}].", this, GPALObjectType.Other);

                            if (null != exitCode && 0 != exitCode)
                                GPAL.PublishSimpleEvent(GPALEventType.WARNING, $"The command on [{Host}] over [{ProtocolName}] exited with code [{exitCode}]: [{ran.Error?.Trim()}]", this, GPALObjectType.Other);
                        }
                    }
                    catch (SshAuthenticationException ex)
                    {
                        Failed(NetworkFailure.Authentication, $"[{Host}] refused the [{ProtocolName}] login for [{ResolvedUserName}]", ex);
                    }
                    catch (Exception ex)
                    {
                        if (true == keys.Refused)
                            Failed(NetworkFailure.HostKey, $"[{Host}] offered host key [{keys.Offered}] over [{ProtocolName}], which is not the one set with .WithHostKeyFingerprint()", ex);
                        else if (true == client?.IsConnected)
                            Failed(NetworkFailure.Command, $"The command could not be run on [{Host}] over [{ProtocolName}]", ex);
                        else
                            Failed(NetworkFailure.Connection, $"Could not reach [{Host}] on port [{Port}] over [{ProtocolName}]", ex);
                    }
                    finally
                    {
                        client?.Dispose();
                        keys.Release();
                    }
                }
            }

#pragma warning disable CS0618 // the obsolete LastExitCode is kept filled for 1.x workflows
            LastExitCode = result?.ExitCode;
#pragma warning restore CS0618
            return this;
        }
    }
}
