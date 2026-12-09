using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Crecisol.EgressAudit;

/// <summary>Inspect actual compiled first-party assembly type references. Never load
/// or execute product assemblies or instantiate network clients in this scanner.</summary>
internal static class Program
{
    private static readonly string[] Assemblies =
        ["Crecisol.Api", "Crecisol.Application", "Crecisol.CredentialSecurity", "Crecisol.Domain", "Crecisol.Infrastructure"];

    private enum Transport { Other, Forbidden, Smtp, Database }

    private static Transport Classify(string ns, string name)
    {
        if (ns == "System.Net.Mail" && name == "SmtpClient") return Transport.Smtp;
        if (ns == "MySqlConnector" || ns.StartsWith("MySqlConnector.", StringComparison.Ordinal))
            return Transport.Database;
        if (ns == "System.Net.Http" || ns.StartsWith("System.Net.Http.", StringComparison.Ordinal) ||
            ns == "System.Net.WebSockets" || ns.StartsWith("System.Net.WebSockets.", StringComparison.Ordinal) ||
            ns == "System.Net.Quic" || ns.StartsWith("System.Net.Quic.", StringComparison.Ordinal) ||
            ns == "System.Net.Sockets" && name is "Socket" or "TcpClient" or "TcpListener" or "UdpClient" ||
            ns == "System.Net" && name is "Dns" or "WebClient" or "WebRequest" or "HttpWebRequest" or
                "FtpWebRequest" or "HttpListener" ||
            ns == "Microsoft.Extensions.DependencyInjection" && name.Contains("HttpClient", StringComparison.Ordinal) ||
            ns == "System.Diagnostics" && name == "Process" ||
            ns == "System.Runtime.InteropServices" && name is "NativeLibrary" or "DllImportAttribute" or "LibraryImportAttribute")
            return Transport.Forbidden;
        return Transport.Other;
    }

    private static void Need(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("I13 NO-GO: " + reason);
    }

    private static HashSet<(string Ns, string Name)> ReadReferences(string path)
    {
        using var file = File.OpenRead(path);
        using var pe = new PEReader(file);
        Need(pe.HasMetadata, "managed assembly required");
        var md = pe.GetMetadataReader();
        Need(md.IsAssembly, "assembly manifest required");
        return md.TypeReferences.Select(handle =>
        {
            var type = md.GetTypeReference(handle);
            return (md.GetString(type.Namespace), md.GetString(type.Name));
        }).ToHashSet();
    }

    private static void Main(string[] args)
    {
        Need(args.Length == 1, "exact compiled API output directory required");
        var directory = Path.GetFullPath(args[0]);
        Need(Directory.Exists(directory), "compiled output absent");
        var found = Directory.EnumerateFiles(directory, "Crecisol.*.dll")
            .Select(Path.GetFileNameWithoutExtension).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Need(found.SequenceEqual(Assemblies.OrderBy(x => x, StringComparer.Ordinal)),
            "first-party assembly inventory changed; review required");

        // A compiled positive detector oracle: these references must actually
        // exist in this QA assembly. No client is constructed or called.
        Type[] probes = [typeof(HttpClient), typeof(SocketsHttpHandler), typeof(Dns),
            typeof(Socket), typeof(TcpClient), typeof(UdpClient), typeof(ClientWebSocket),
            typeof(SmtpClient), typeof(System.Diagnostics.Process)];
        var self = ReadReferences(typeof(Program).Assembly.Location);
        foreach (var type in probes)
        {
            Need(self.Contains((type.Namespace!, type.Name)), "compiled detector probe missing");
            var expected = type == typeof(SmtpClient) ? Transport.Smtp : Transport.Forbidden;
            Need(Classify(type.Namespace!, type.Name) == expected, "transport classification probe missed");
        }
        Need(Classify("System.Net", "IPAddress") == Transport.Other, "IP value is not egress");
        Need(Classify("System.Net.Mail", "MailAddress") == Transport.Other, "mail value is not egress");
        Need(Classify("MySqlConnector", "MySqlConnection") == Transport.Database, "database classification");

        int inspected = 0, mail = 0, database = 0;
        foreach (string name in Assemblies)
        {
            var references = ReadReferences(Path.Combine(directory, name + ".dll"));
            Need(references.Count > 0, "empty reference inventory " + name);
            int smtpCount = 0, dbCount = 0;
            foreach (var (ns, type) in references)
            {
                switch (Classify(ns, type))
                {
                    case Transport.Forbidden:
                        throw new InvalidOperationException("I13 NO-GO: unreviewed direct transport " + name + " " + ns + "." + type);
                    case Transport.Smtp:
                        Need(name == "Crecisol.Infrastructure", "SMTP outside reviewed infrastructure");
                        smtpCount++; break;
                    case Transport.Database:
                        Need(name is "Crecisol.Infrastructure" or "Crecisol.Api",
                            "database driver outside approved layers");
                        dbCount++; break;
                }
            }
            inspected += references.Count;
            mail += smtpCount;
            database += dbCount;
            Console.WriteLine($"I13 metadata {name}: references={references.Count}, SMTP={smtpCount}, MySQL={dbCount}");
        }
        Need(mail == 1, "reviewed SMTP reference not present exactly once");
        Need(database > 0, "real database driver references absent");
        Console.WriteLine($"PASS C07 I13 metadata: {Assemblies.Length} first-party assemblies, {inspected} distinct per-assembly type references, {probes.Length + 3} detector checks; no unreviewed direct transport.");
    }
}
