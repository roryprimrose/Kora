# Kora script host bootstrap. Kora sends this trusted text over the private standard input of a
# pwsh.exe it launched. It compiles Kora's permission-checked commands, reports what the script could
# touch, waits for Kora to start the run, and runs the script in a restricted session:
# ConstrainedLanguage, no providers, no applications or script files, and only the commands below.
# The host admits file commands only for a contained process; their effects run in Kora's broker.
# An ambient process retains D12's refusal. No filesystem operation runs in the script runspace.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$PSModuleAutoloadingPreference = 'None'
try {
    Import-Module -Name (Join-Path $PSHOME 'Modules\Microsoft.PowerShell.Utility\Microsoft.PowerShell.Utility.psd1')
    Add-Type -Language CSharp -TypeDefinition @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;
using System.Management.Automation.Runspaces;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Tasks;

namespace Kora.ScriptHost
{
    public static class Channel
    {
        private static readonly object Gate = new object();
        private static readonly JsonWriterOptions Options = new JsonWriterOptions { Encoder = JavaScriptEncoder.Default };
        private static long next;
        private static int outputCharacters;
        private static bool outputTruncated;
        public const int MaximumOutputCharacters = 65536;
        public static string BaseFolder = string.Empty;
        public static string Nonce = string.Empty;
        public static bool Files;

        public static void Send(Action<Utf8JsonWriter> write)
        {
            lock (Gate)
            {
                using (var buffer = new MemoryStream())
                {
                    using (var json = new Utf8JsonWriter(buffer, Options))
                    {
                        json.WriteStartObject();
                        json.WriteString("nonce", Nonce);
                        write(json);
                        json.WriteEndObject();
                    }
                    Console.Out.Write(Encoding.ASCII.GetString(buffer.ToArray()));
                    Console.Out.Write('\n');
                    Console.Out.Flush();
                }
            }
        }

        public static JsonDocument Receive()
        {
            var line = Console.In.ReadLine();
            if (line == null) { throw new IOException("Kora closed the script channel."); }
            var message = JsonDocument.Parse(line);
            if (Nonce.Length != 0 && message.RootElement.GetProperty("nonce").GetString() != Nonce)
            {
                message.Dispose();
                throw new IOException("Kora sent an unbound reply.");
            }
            return message;
        }

        public static void Text(string type, string text)
        {
            if (string.IsNullOrEmpty(text)) { return; }
            lock (Gate)
            {
                if (outputTruncated) { return; }
                var remaining = MaximumOutputCharacters - outputCharacters;
                if (text.Length > remaining)
                {
                    text = text.Substring(0, Math.Max(0, remaining));
                    outputTruncated = true;
                }
                outputCharacters += text.Length;
                if (text.Length > 0) { Send(w => { w.WriteString("type", type); w.WriteString("text", text); }); }
                if (outputTruncated) { Send(w => w.WriteString("type", "truncated")); }
            }
        }

        public static bool Ask(string kind, string target, string operation)
        {
            lock (Gate)
            {
                var id = ++next;
                Send(w =>
                {
                    w.WriteString("type", "access");
                    w.WriteNumber("id", id);
                    w.WriteString("kind", kind);
                    w.WriteString("target", target);
                    w.WriteString("operation", operation);
                });
                return Reply(id);
            }
        }

        public static JsonDocument Run(string program, string[] arguments)
        {
            lock (Gate)
            {
                var id = ++next;
                Send(w =>
                {
                    w.WriteString("type", "program");
                    w.WriteNumber("id", id);
                    w.WriteString("target", program);
                    w.WriteStartArray("arguments");
                    foreach (var argument in arguments) { w.WriteStringValue(argument ?? string.Empty); }
                    w.WriteEndArray();
                });
                var reply = Receive();
                var root = reply.RootElement;
                if (root.GetProperty("type").GetString() != "program-result" || root.GetProperty("id").GetInt64() != id)
                {
                    reply.Dispose();
                    throw new IOException("Kora sent a reply for a different request.");
                }

                return reply;
            }
        }

        public static JsonDocument File(int operation, string path, int kind, string destination,
            string content, bool recurse, bool force, bool detectKind, string filter, bool onlyFiles, bool onlyFolders)
        {
            lock (Gate)
            {
                var id = ++next;
                Send(w =>
                {
                    w.WriteString("type", "file");
                    w.WriteNumber("id", id);
                    w.WriteStartObject("request");
                    w.WriteNumber("Operation", operation);
                    w.WriteString("Path", path);
                    w.WriteNumber("TargetKind", kind);
                    if (destination != null) { w.WriteString("Destination", destination); }
                    w.WriteString("Content", content ?? string.Empty);
                    w.WriteBoolean("Recurse", recurse);
                    w.WriteBoolean("Force", force);
                    w.WriteBoolean("DetectKind", detectKind);
                    if (filter != null) { w.WriteString("Filter", filter); }
                    w.WriteBoolean("OnlyFiles", onlyFiles);
                    w.WriteBoolean("OnlyFolders", onlyFolders);
                    w.WriteEndObject();
                });
                var reply = Receive();
                if (reply.RootElement.GetProperty("type").GetString() != "file-result"
                    || reply.RootElement.GetProperty("id").GetInt64() != id)
                {
                    reply.Dispose();
                    throw new IOException("Kora sent a reply for a different file request.");
                }
                return reply;
            }
        }

        private static bool Reply(long id)
        {
            using (var reply = Receive())
            {
                var root = reply.RootElement;
                if (root.GetProperty("type").GetString() != "decision" || root.GetProperty("id").GetInt64() != id)
                { throw new IOException("Kora sent a reply for a different request."); }
                return root.GetProperty("allow").GetBoolean();
            }
        }
    }

    public static class Paths
    {
        private static readonly char[] Unusable = { '*', '?', '"', '<', '>', '|' };

        public static string Resolve(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) { throw new ArgumentException("A file or folder path is required."); }
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal)
                || path.StartsWith("//", StringComparison.Ordinal))
            { throw new ArgumentException("Scripts can't use device paths."); }
            if (Path.IsPathRooted(path) && !Path.IsPathFullyQualified(path))
            { throw new ArgumentException("Use a full path such as C:\\Folder\\File.txt, or a path inside your user folder."); }
            var full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(Channel.BaseFolder, path));
            if (full.IndexOf(':', 2) >= 0 || full.IndexOfAny(Unusable) >= 0)
            { throw new ArgumentException("That path has characters Kora scripts can't use."); }
            full = full.TrimEnd('\\', '/');
            if (full.Length == 2 && full[1] == ':') { full += "\\"; }
            return full;
        }

        public static string Program(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) { throw new ArgumentException("A program path is required."); }
            if (name.IndexOfAny(new[] { '\\', '/', ':' }) >= 0)
            {
                var full = Resolve(name);
                if (!File.Exists(full)) { throw new FileNotFoundException("That program couldn't be found."); }
                return full;
            }
            var extensions = (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.COM").Split(';', StringSplitOptions.RemoveEmptyEntries);
            foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                string candidateFolder;
                try { candidateFolder = Path.GetFullPath(folder.Trim('"')); }
                catch (Exception) { continue; }
                foreach (var candidate in Path.HasExtension(name) ? new[] { name } : extensions.Select(extension => name + extension))
                {
                    var full = Path.Combine(candidateFolder, candidate);
                    if (File.Exists(full) && (full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                        || full.EndsWith(".com", StringComparison.OrdinalIgnoreCase)))
                    { return Resolve(full); }
                }
            }
            throw new FileNotFoundException("That program couldn't be found. Use its full path.");
        }

        public static string Origin(string address)
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
                || string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
            { throw new ArgumentException("Use a full web address that starts with https:// or http://."); }
            return uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped).ToLowerInvariant();
        }
    }

    public abstract class KoraCommand : PSCmdlet
    {
        protected void Require(string kind, string target, string operation)
        {
            if (!Channel.Ask(kind, target, operation))
            {
                ThrowTerminatingError(new ErrorRecord(new UnauthorizedAccessException(
                    "Kora didn't allow this script to " + Describe(operation) + " " + target + "."),
                    "KoraPermissionDenied", ErrorCategory.PermissionDenied, target));
            }
        }

        protected void Fail(string message, Exception inner, object target)
        {
            ThrowTerminatingError(new ErrorRecord(new InvalidOperationException(message, inner),
                "KoraCommandFailed", ErrorCategory.InvalidOperation, target));
        }

        protected string ResolvePath(string path)
        {
            try { return Paths.Resolve(path); }
            catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException || exception is PathTooLongException)
            {
                ThrowTerminatingError(new ErrorRecord(exception, "KoraInvalidPath", ErrorCategory.InvalidArgument, path));
                throw;
            }
        }

        private static string Describe(string operation)
        {
            switch (operation)
            {
                case "write": return "change";
                case "fetch": return "contact";
                default: return operation;
            }
        }

        // This runner isn't contained, so a file access grant couldn't be enforced (D12).
        protected void RefuseFileAccess(object target)
        {
            ThrowTerminatingError(new ErrorRecord(new UnauthorizedAccessException(
                "Scripts can't use files or folders yet. Kora needs a locked-down runner first."),
                "KoraFileAccessUnavailable", ErrorCategory.PermissionDenied, target));
        }

        protected JsonDocument File(int operation, string path, bool directory = false, string destination = null,
            string content = "", bool recurse = false, bool force = false, bool detectKind = false,
            string filter = null, bool onlyFiles = false, bool onlyFolders = false)
        {
            if (!Channel.Files) { RefuseFileAccess(path); }
            var reply = Channel.File(operation, ResolvePath(path ?? Channel.BaseFolder), directory ? 1 : 0,
                destination == null ? null : ResolvePath(destination), content, recurse, force, detectKind, filter, onlyFiles, onlyFolders);
            var result = reply.RootElement.GetProperty("result");
            if (!result.GetProperty("Completed").GetBoolean())
            {
                var message = result.GetProperty("Message").GetString();
                reply.Dispose();
                Fail(message, null, path);
            }
            return reply;
        }
    }

    // The file and folder commands keep their usual parameters so a script gets Kora's plain refusal
    // instead of a missing-command or parameter error.
    [Cmdlet(VerbsCommon.Get, "Content")]
    public sealed class GetContentCommand : KoraCommand
    {
        [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
        [Alias("LiteralPath", "FullName")]
        public string[] Path { get; set; }
        [Parameter] public SwitchParameter Raw { get; set; }
        [Parameter] public int TotalCount { get; set; } = -1;
        [Parameter] public int Tail { get; set; } = -1;
        protected override void ProcessRecord()
        {
            foreach (var path in Path)
            {
                using (var reply = File(0, path))
                {
                    var text = reply.RootElement.GetProperty("result").GetProperty("Content").GetString();
                    if (Raw) { WriteObject(text); }
                    else
                    {
                        var lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
                        var values = Tail >= 0 ? lines.Skip(Math.Max(0, lines.Length - Tail))
                            : TotalCount >= 0 ? lines.Take(TotalCount) : lines.AsEnumerable();
                        foreach (var line in values) { WriteObject(line); }
                    }
                }
            }
        }
    }

    public abstract class WriteContentCommand : KoraCommand
    {
        [Parameter(Mandatory = true, Position = 0)] [Alias("LiteralPath")] public string Path { get; set; }
        [Parameter(Position = 1, ValueFromPipeline = true)] [AllowNull] [AllowEmptyCollection] public object[] Value { get; set; }
        [Parameter] public SwitchParameter NoNewline { get; set; }
        private readonly List<string> values = new List<string>();
        protected override void ProcessRecord()
        {
            foreach (var item in Value ?? Array.Empty<object>()) { values.Add(LanguagePrimitives.ConvertTo<string>(item)); }
        }
        protected override void EndProcessing()
        {
            var content = string.Join(NoNewline ? "" : Environment.NewLine, values)
                + (!NoNewline && values.Count > 0 ? Environment.NewLine : "");
            using (File(this is AddContentCommand ? 2 : 1, Path, content: content)) { }
        }
    }

    [Cmdlet(VerbsCommon.Set, "Content")]
    public sealed class SetContentCommand : WriteContentCommand { }

    [Cmdlet(VerbsCommon.Add, "Content")]
    public sealed class AddContentCommand : WriteContentCommand { }

    [Cmdlet(VerbsCommon.Get, "ChildItem")]
    public sealed class GetChildItemCommand : KoraCommand
    {
        [Parameter(Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
        [Alias("LiteralPath", "FullName")]
        public string Path { get; set; }
        [Parameter(Position = 1)] public string Filter { get; set; }
        [Parameter] public SwitchParameter Recurse { get; set; }
        [Parameter] public new SwitchParameter File { get; set; }
        [Parameter] public SwitchParameter Directory { get; set; }
        protected override void ProcessRecord()
        {
            using (var reply = base.File(3, Path, true, recurse: Recurse, filter: Filter, onlyFiles: File, onlyFolders: Directory))
            {
                foreach (var entry in reply.RootElement.GetProperty("result").GetProperty("Entries").EnumerateArray())
                {
                    var path = entry.GetProperty("Path").GetString();
                    var item = new PSObject();
                    item.Properties.Add(new PSNoteProperty("FullName", path));
                    item.Properties.Add(new PSNoteProperty("Name", System.IO.Path.GetFileName(path)));
                    item.Properties.Add(new PSNoteProperty("PSIsContainer", entry.GetProperty("IsDirectory").GetBoolean()));
                    WriteObject(item);
                }
            }
        }
    }

    [Cmdlet(VerbsDiagnostic.Test, "Path")]
    [OutputType(typeof(bool))]
    public sealed class TestPathCommand : KoraCommand
    {
        [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)] [Alias("LiteralPath")] public string Path { get; set; }
        [Parameter] [ValidateSet("Any", "Leaf", "Container")] public string PathType { get; set; } = "Any";
        protected override void ProcessRecord()
        {
            using (var reply = File(4, Path, PathType == "Container", detectKind: PathType == "Any"))
            { WriteObject(reply.RootElement.GetProperty("result").GetProperty("Exists").GetBoolean()); }
        }
    }

    [Cmdlet(VerbsCommon.New, "Item")]
    public sealed class NewItemCommand : KoraCommand
    {
        [Parameter(Mandatory = true, Position = 0)] public string Path { get; set; }
        [Parameter] [ValidateSet("File", "Directory")] public string ItemType { get; set; } = "File";
        [Parameter(ValueFromPipeline = true)] public object Value { get; set; }
        [Parameter] public SwitchParameter Force { get; set; }
        protected override void ProcessRecord()
        {
            using (File(5, Path, ItemType == "Directory", content: LanguagePrimitives.ConvertTo<string>(Value), force: Force)) { }
        }
    }

    [Cmdlet(VerbsCommon.Remove, "Item")]
    public sealed class RemoveItemCommand : KoraCommand
    {
        [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
        [Alias("LiteralPath", "FullName")]
        public string[] Path { get; set; }
        [Parameter] public SwitchParameter Recurse { get; set; }
        [Parameter] public SwitchParameter Force { get; set; }
        protected override void ProcessRecord()
        {
            foreach (var path in Path)
            {
                // Target kind is explicit: the broker never probes an unreviewed child from the runspace.
                using (File(6, path, recurse: Recurse, force: Force, detectKind: true)) { }
            }
        }
    }

    public abstract class TransferItemCommand : KoraCommand
    {
        [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true)]
        [Alias("LiteralPath", "FullName")]
        public string Path { get; set; }
        [Parameter(Mandatory = true, Position = 1)] public string Destination { get; set; }
        [Parameter] public SwitchParameter Force { get; set; }
        protected override void ProcessRecord()
        {
            using (File(this is CopyItemCommand ? 7 : 8, Path, destination: Destination, force: Force, detectKind: true)) { }
        }
    }

    [Cmdlet(VerbsCommon.Copy, "Item")]
    public sealed class CopyItemCommand : TransferItemCommand { }

    [Cmdlet(VerbsCommon.Move, "Item")]
    public sealed class MoveItemCommand : TransferItemCommand { }

    [Cmdlet(VerbsCommon.Join, "Path")]
    public sealed class JoinPathCommand : PSCmdlet
    {
        [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)] public string Path { get; set; }
        [Parameter(Mandatory = true, Position = 1)] public string ChildPath { get; set; }
        [Parameter(Position = 2, ValueFromRemainingArguments = true)] public string[] AdditionalChildPath { get; set; }

        protected override void ProcessRecord()
        {
            var result = Path.TrimEnd('\\', '/');
            foreach (var part in new[] { ChildPath }.Concat(AdditionalChildPath ?? Array.Empty<string>()))
            { result += "\\" + part.Trim('\\', '/'); }
            WriteObject(result);
        }
    }

    [Cmdlet(VerbsCommon.Split, "Path")]
    public sealed class SplitPathCommand : PSCmdlet
    {
        [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)] public string Path { get; set; }
        [Parameter] public SwitchParameter Leaf { get; set; }
        [Parameter] public SwitchParameter LeafBase { get; set; }
        [Parameter] public SwitchParameter Extension { get; set; }
        [Parameter] public SwitchParameter Parent { get; set; }

        protected override void ProcessRecord()
        {
            var trimmed = Path.TrimEnd('\\', '/');
            WriteObject(Leaf ? System.IO.Path.GetFileName(trimmed)
                : LeafBase ? System.IO.Path.GetFileNameWithoutExtension(trimmed)
                : Extension ? System.IO.Path.GetExtension(trimmed)
                : System.IO.Path.GetDirectoryName(trimmed) ?? string.Empty);
        }
    }

    // Kora starts the program itself, inside the run's job and without this channel, then returns its output.
    [Cmdlet(VerbsLifecycle.Start, "KoraProgram")]
    public sealed class StartKoraProgramCommand : KoraCommand
    {
        [Parameter(Mandatory = true, Position = 0)] public string FilePath { get; set; }
        [Parameter(Position = 1)] public string[] ArgumentList { get; set; }

        protected override void ProcessRecord()
        {
            if (Channel.Files) { Fail("Contained scripts cannot start programs with normal Windows access.", null, FilePath); }
            string program = null;
            try { program = Paths.Program(FilePath); }
            catch (Exception exception) when (exception is IOException || exception is ArgumentException)
            { Fail(exception.Message, exception, FilePath); }
            using (var reply = Channel.Run(program, ArgumentList ?? Array.Empty<string>()))
            {
                var root = reply.RootElement;
                if (!root.GetProperty("allow").GetBoolean())
                {
                    ThrowTerminatingError(new ErrorRecord(new UnauthorizedAccessException(
                        "Kora didn't allow this script to run " + program + "."), "KoraPermissionDenied", ErrorCategory.PermissionDenied, program));
                }
                var result = new PSObject();
                result.Properties.Add(new PSNoteProperty("ExitCode", root.GetProperty("exitCode").GetInt32()));
                result.Properties.Add(new PSNoteProperty("Output", root.GetProperty("output").GetString()));
                result.Properties.Add(new PSNoteProperty("Error", root.GetProperty("error").GetString()));
                WriteObject(result);
            }
        }
    }
    public abstract class WebCommand : KoraCommand
    {
        private const int MaximumBytes = 4 * 1024 * 1024;
        [Parameter(Mandatory = true, Position = 0)] public string Uri { get; set; }
        [Parameter] [ValidateSet("Get", "Head", "Post", "Put", "Patch", "Delete")] public string Method { get; set; } = "Get";
        [Parameter] public string Body { get; set; }
        [Parameter] public string ContentType { get; set; }
        [Parameter] public Hashtable Headers { get; set; }

        protected WebReply Send()
        {
            if (Channel.Files) { Fail("Web requests are not enabled for this contained script profile.", null, Uri); }
            string origin = null;
            try { origin = Paths.Origin(Uri); }
            catch (ArgumentException exception) { Fail(exception.Message, exception, Uri); }
            var address = new System.Uri(Uri);
            var method = new HttpMethod(Method.ToUpperInvariant());
            var body = Body;
            using (var handler = new HttpClientHandler { AllowAutoRedirect = false })
            using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) })
            {
                for (var hop = 0; hop < 6; hop++)
                {
                    origin = Paths.Origin(address.AbsoluteUri);
                    Require("web", origin, "fetch");
                    using (var request = new HttpRequestMessage(method, address))
                    {
                        if (body != null)
                        { request.Content = new StringContent(body, Encoding.UTF8, string.IsNullOrEmpty(ContentType) ? "text/plain" : ContentType); }
                        foreach (DictionaryEntry header in Headers ?? new Hashtable())
                        {
                            var name = LanguagePrimitives.ConvertTo<string>(header.Key);
                            var value = LanguagePrimitives.ConvertTo<string>(header.Value);
                            if (!request.Headers.TryAddWithoutValidation(name, value) && request.Content != null)
                            { request.Content.Headers.TryAddWithoutValidation(name, value); }
                        }
                        HttpResponseMessage response = null;
                        try { response = client.Send(request, HttpCompletionOption.ResponseHeadersRead); }
                        catch (Exception exception) when (exception is HttpRequestException || exception is TaskCanceledException)
                        { Fail("Couldn't reach " + origin + ": " + exception.Message, exception, origin); }
                        using (response)
                        {
                            var status = (int)response.StatusCode;
                            if (status >= 300 && status < 400 && response.Headers.Location != null)
                            {
                                address = response.Headers.Location.IsAbsoluteUri ? response.Headers.Location : new System.Uri(address, response.Headers.Location);
                                if (status != 307 && status != 308) { method = HttpMethod.Get; body = null; }
                                continue;
                            }
                            var bytes = new MemoryStream();
                            using (var stream = response.Content.ReadAsStream())
                            {
                                var buffer = new byte[81920];
                                int read;
                                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                                {
                                    if (bytes.Length + read > MaximumBytes) { Fail("The response from " + origin + " is larger than 4 MB.", null, origin); }
                                    bytes.Write(buffer, 0, read);
                                }
                            }
                            var headers = new Hashtable(StringComparer.OrdinalIgnoreCase);
                            foreach (var header in response.Headers.Concat(response.Content.Headers))
                            { headers[header.Key] = string.Join(", ", header.Value); }
                            return new WebReply(status, response.ReasonPhrase ?? string.Empty, Encoding.UTF8.GetString(bytes.ToArray()),
                                response.Content.Headers.ContentType?.MediaType ?? string.Empty, headers);
                        }
                    }
                }
            }
            Fail("Too many redirects from " + origin + ".", null, origin);
            return null;
        }
    }

    public sealed class WebReply
    {
        public WebReply(int status, string reason, string content, string mediaType, Hashtable headers)
        { Status = status; Reason = reason; Content = content; MediaType = mediaType; Headers = headers; }
        public int Status { get; }
        public string Reason { get; }
        public string Content { get; }
        public string MediaType { get; }
        public Hashtable Headers { get; }
    }

    [Cmdlet(VerbsLifecycle.Invoke, "WebRequest")]
    public sealed class InvokeWebRequestCommand : WebCommand
    {
        protected override void ProcessRecord()
        {
            var response = Send();
            var result = new PSObject();
            result.Properties.Add(new PSNoteProperty("StatusCode", response.Status));
            result.Properties.Add(new PSNoteProperty("StatusDescription", response.Reason));
            result.Properties.Add(new PSNoteProperty("Content", response.Content));
            result.Properties.Add(new PSNoteProperty("Headers", response.Headers));
            WriteObject(result);
        }
    }

    [Cmdlet(VerbsLifecycle.Invoke, "RestMethod")]
    public sealed class InvokeRestMethodCommand : WebCommand
    {
        protected override void ProcessRecord()
        {
            var response = Send();
            if (response.MediaType.IndexOf("json", StringComparison.OrdinalIgnoreCase) >= 0 && response.Content.Length > 0)
            {
                var convert = ScriptRunner.Utility.GetType("Microsoft.PowerShell.Commands.JsonObject", true)
                    .GetMethod("ConvertFromJson", new[] { typeof(string), typeof(ErrorRecord).MakeByRefType() });
                var arguments = new object[] { response.Content, null };
                var parsed = convert.Invoke(null, arguments);
                if (arguments[1] == null) { WriteObject(parsed, true); return; }
            }
            WriteObject(response.Content);
        }
    }

    // Replaces ForEach-Object, whose -Parallel would run script blocks outside the restricted session.
    // Variables changed inside the script block are not kept; use a foreach loop for that.
    [Cmdlet("ForEach", "Object")]
    public sealed class ForEachObjectCommand : PSCmdlet
    {
        [Parameter(ValueFromPipeline = true)] public PSObject InputObject { get; set; }
        [Parameter(Mandatory = true, Position = 0)] public ScriptBlock[] Process { get; set; }
        [Parameter] public ScriptBlock Begin { get; set; }
        [Parameter] public ScriptBlock End { get; set; }

        protected override void BeginProcessing() { Run(Begin, null); }

        protected override void ProcessRecord()
        {
            foreach (var block in Process) { Run(block, InputObject); }
        }

        protected override void EndProcessing() { Run(End, null); }

        private void Run(ScriptBlock block, PSObject item)
        {
            if (block == null) { return; }
            var variables = new List<PSVariable> { new PSVariable("_", item), new PSVariable("PSItem", item) };
            foreach (var result in block.InvokeWithContext(null, variables)) { WriteObject(result); }
        }
    }

    public static class Review
    {
        private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["iwr"] = "Invoke-WebRequest", ["irm"] = "Invoke-RestMethod",
        };

        public static void Send(string script)
        {
            Token[] tokens;
            ParseError[] errors;
            var ast = Parser.ParseInput(script, out tokens, out errors);
            var resources = new List<(string Kind, string Target, string Operation)>();
            foreach (CommandAst command in ast.FindAll(node => node is CommandAst, true))
            {
                var name = command.GetCommandName();
                if (name == null) { continue; }
                if (Aliases.TryGetValue(name, out var canonical)) { name = canonical; }
                var bound = Bind(command);
                IEnumerable<string> Values(string parameter, int position, params string[] aliases)
                {
                    foreach (var key in new[] { parameter }.Concat(aliases))
                    { if (bound.Named.TryGetValue(key, out var value)) { return value; } }
                    return position >= 0 && position < bound.Positional.Count ? bound.Positional[position] : Enumerable.Empty<string>();
                }
                switch (name.ToLowerInvariant())
                {
                    case "start-koraprogram":
                        foreach (var value in Values("FilePath", 0))
                        {
                            try { resources.Add(("program", Paths.Program(value), "run")); }
                            catch (Exception) { }
                        }
                        break;
                    case "invoke-webrequest": case "invoke-restmethod":
                        foreach (var value in Values("Uri", 0))
                        {
                            try { resources.Add(("web", Paths.Origin(value), "fetch")); }
                            catch (Exception) { }
                        }
                        break;
                }
            }
            var unique = resources.Distinct().Take(200).ToList();
            Channel.Send(w =>
            {
                w.WriteString("type", "review");
                w.WriteStartArray("resources");
                foreach (var item in unique)
                {
                    w.WriteStartObject();
                    w.WriteString("kind", item.Kind);
                    w.WriteString("target", item.Target);
                    w.WriteString("operation", item.Operation);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteStartArray("problems");
                foreach (var error in errors.Take(20))
                {
                    w.WriteStartObject();
                    w.WriteNumber("line", error.Extent.StartLineNumber);
                    w.WriteString("message", error.Message.Length > 300 ? error.Message.Substring(0, 300) : error.Message);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            });
        }

        private sealed class Binding
        {
            public List<IEnumerable<string>> Positional { get; } = new List<IEnumerable<string>>();
            public Dictionary<string, IEnumerable<string>> Named { get; } = new Dictionary<string, IEnumerable<string>>(StringComparer.OrdinalIgnoreCase);
        }

        private static Binding Bind(CommandAst command)
        {
            var result = new Binding();
            var elements = command.CommandElements;
            for (var index = 1; index < elements.Count; index++)
            {
                if (elements[index] is CommandParameterAst parameter)
                {
                    var argument = parameter.Argument;
                    if (argument == null && index + 1 < elements.Count && !(elements[index + 1] is CommandParameterAst))
                    { argument = elements[++index] as ExpressionAst; }
                    result.Named[parameter.ParameterName] = Constants(argument);
                }
                else { result.Positional.Add(Constants(elements[index] as ExpressionAst)); }
            }
            return result;
        }

        private static IEnumerable<string> Constants(ExpressionAst expression)
        {
            switch (expression)
            {
                case StringConstantExpressionAst constant: return new[] { constant.Value };
                case ExpandableStringExpressionAst expandable when expandable.NestedExpressions.Count == 0: return new[] { expandable.Value };
                case ArrayLiteralAst array: return array.Elements.SelectMany(Constants).ToArray();
                case ParenExpressionAst paren when paren.Pipeline is PipelineAst pipeline && pipeline.PipelineElements.Count == 1
                    && pipeline.PipelineElements[0] is CommandExpressionAst inner:
                    return Constants(inner.Expression);
                default: return Enumerable.Empty<string>();
            }
        }
    }

    public static class ScriptRunner
    {
        public static readonly Assembly Utility = Assembly.Load("Microsoft.PowerShell.Commands.Utility");

        private static readonly string[] Commands =
        {
            "Where-Object", "Select-Object", "Sort-Object", "Group-Object", "Measure-Object", "Out-String", "Out-Null",
            "Write-Output", "Write-Error", "Write-Warning", "Write-Verbose", "Write-Information", "Write-Host",
            "ConvertTo-Json", "ConvertFrom-Json", "ConvertTo-Csv", "ConvertFrom-Csv", "Get-Date", "New-TimeSpan",
            "Start-Sleep", "Get-Random", "Join-String", "Format-Table", "Format-List", "Compare-Object",
        };

        private static readonly Type[] KoraCommands =
        {
            typeof(GetContentCommand), typeof(SetContentCommand), typeof(AddContentCommand), typeof(GetChildItemCommand),
            typeof(TestPathCommand), typeof(NewItemCommand), typeof(RemoveItemCommand), typeof(CopyItemCommand),
            typeof(MoveItemCommand), typeof(JoinPathCommand), typeof(SplitPathCommand), typeof(StartKoraProgramCommand),
            typeof(InvokeWebRequestCommand), typeof(InvokeRestMethodCommand),
            typeof(ForEachObjectCommand),
        };

        private static readonly Dictionary<string, string> CommandAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["%"] = "ForEach-Object", ["foreach"] = "ForEach-Object", ["?"] = "Where-Object", ["where"] = "Where-Object",
            ["select"] = "Select-Object", ["sort"] = "Sort-Object", ["group"] = "Group-Object", ["measure"] = "Measure-Object",
            ["echo"] = "Write-Output", ["write"] = "Write-Output", ["gc"] = "Get-Content", ["cat"] = "Get-Content",
            ["type"] = "Get-Content", ["sc"] = "Set-Content", ["ac"] = "Add-Content", ["gci"] = "Get-ChildItem",
            ["ls"] = "Get-ChildItem", ["dir"] = "Get-ChildItem", ["ni"] = "New-Item", ["ri"] = "Remove-Item",
            ["rm"] = "Remove-Item", ["del"] = "Remove-Item", ["rd"] = "Remove-Item", ["rmdir"] = "Remove-Item",
            ["cp"] = "Copy-Item", ["copy"] = "Copy-Item", ["cpi"] = "Copy-Item", ["mv"] = "Move-Item", ["move"] = "Move-Item",
            ["mi"] = "Move-Item", ["iwr"] = "Invoke-WebRequest", ["irm"] = "Invoke-RestMethod", ["ft"] = "Format-Table",
            ["fl"] = "Format-List", ["sleep"] = "Start-Sleep", ["compare"] = "Compare-Object",
        };

        public static int Run()
        {
            string script;
            using (var message = Channel.Receive())
            {
                var root = message.RootElement;
                if (root.GetProperty("type").GetString() != "script") { throw new IOException("Kora didn't send a script."); }
                script = root.GetProperty("text").GetString() ?? string.Empty;
                Channel.Nonce = root.GetProperty("nonce").GetString() ?? throw new IOException("The script nonce is missing.");
                Channel.Files = root.GetProperty("files").GetBoolean();
                Channel.BaseFolder = Paths.Resolve(root.GetProperty("base").GetString() ?? string.Empty);
            }
            Review.Send(script);
            using (var decision = Channel.Receive())
            {
                if (decision.RootElement.GetProperty("type").GetString() != "start") { return 0; }
            }
            var state = InitialSessionState.Create();
            state.LanguageMode = PSLanguageMode.ConstrainedLanguage;
            state.ThrowOnRunspaceOpenError = true;
            state.Variables.Add(new SessionStateVariableEntry("PSModuleAutoloadingPreference", "None", string.Empty));
            var assemblies = new[] { typeof(PSCmdlet).Assembly, Utility };
            foreach (var name in Commands) { state.Commands.Add(new SessionStateCmdletEntry(name, FindCommand(assemblies, name), null)); }
            foreach (var type in KoraCommands)
            {
                var attribute = (CmdletAttribute)type.GetCustomAttributes(typeof(CmdletAttribute), false).Single();
                state.Commands.Add(new SessionStateCmdletEntry(attribute.VerbName + "-" + attribute.NounName, type, null));
            }
            foreach (var alias in CommandAliases) { state.Commands.Add(new SessionStateAliasEntry(alias.Key, alias.Value)); }
            var succeeded = false;
            using (var runspace = RunspaceFactory.CreateRunspace(state))
            {
                runspace.ThreadOptions = PSThreadOptions.UseCurrentThread;
                runspace.Open();
                using (var shell = PowerShell.Create())
                {
                    shell.Runspace = runspace;
                    shell.AddScript(script);
                    shell.AddCommand(new CmdletInfo("Out-String", FindCommand(assemblies, "Out-String"))).AddParameter("Stream");
                    var output = new PSDataCollection<PSObject>();
                    output.DataAdded += (sender, args) => Channel.Text("output", Format(output[args.Index]));
                    shell.Streams.Error.DataAdded += (sender, args) => Channel.Text("error", Describe(shell.Streams.Error[args.Index]));
                    shell.Streams.Warning.DataAdded += (sender, args) => Channel.Text("output", "WARNING: " + shell.Streams.Warning[args.Index].Message);
                    shell.Streams.Information.DataAdded += (sender, args) =>
                        Channel.Text("output", Convert.ToString(shell.Streams.Information[args.Index].MessageData));
                    try
                    {
                        shell.Invoke<PSObject, PSObject>(null, output, new PSInvocationSettings());
                        succeeded = !shell.HadErrors;
                    }
                    catch (RuntimeException exception)
                    {
                        Channel.Text("error", Describe(exception.ErrorRecord));
                    }
                }
            }
            Channel.Send(w => { w.WriteString("type", "done"); w.WriteBoolean("ok", succeeded); });
            return 0;
        }

        private static string Format(PSObject item) => item == null ? string.Empty : Convert.ToString(item.BaseObject);

        private static string Describe(ErrorRecord error)
        {
            var line = error.InvocationInfo != null && error.InvocationInfo.ScriptLineNumber > 0
                ? "Line " + error.InvocationInfo.ScriptLineNumber + ": " : string.Empty;
            return line + (error.ErrorDetails?.Message ?? error.Exception?.Message ?? error.ToString());
        }

        private static Type FindCommand(Assembly[] assemblies, string name)
        {
            foreach (var type in assemblies.SelectMany(assembly => assembly.GetExportedTypes()))
            {
                if (!typeof(Cmdlet).IsAssignableFrom(type)) { continue; }
                var attribute = (CmdletAttribute)type.GetCustomAttributes(typeof(CmdletAttribute), false).FirstOrDefault();
                if (attribute != null && string.Equals(attribute.VerbName + "-" + attribute.NounName, name, StringComparison.Ordinal))
                { return type; }
            }
            throw new InvalidOperationException("A required PowerShell command is missing: " + name);
        }
    }
}
'@
    exit [Kora.ScriptHost.ScriptRunner]::Run()
}
catch {
    [Console]::Error.WriteLine('The Kora script host could not run.')
    exit 1
}
