// claude-codex-bridge installer
// Copies bridge.ps1 to %LOCALAPPDATA%\claude-codex-bridge and registers it
// as an MCP server in both Claude Code and Codex CLI.
//   claude-codex-bridge-setup.exe              install / repair
//   claude-codex-bridge-setup.exe --uninstall  remove everything
//   add --no-pause to skip "press any key" at the end
// Written for the C# 5 compiler that ships with Windows (.NET Framework 4).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;

class Installer
{
    const string ClaudeServerName = "codex-bridge";   // name inside Claude Code
    const string CodexServerName  = "claude-bridge";  // name inside Codex

    static int Main(string[] args)
    {
        bool uninstall = false, noPause = false;
        foreach (string a in args)
        {
            string s = a.ToLowerInvariant();
            if (s == "--uninstall" || s == "/uninstall" || s == "-u") uninstall = true;
            if (s == "--no-pause") noPause = true;
        }

        Console.OutputEncoding = Encoding.UTF8;
        Title("Claude <-> Codex bridge " + (uninstall ? "UNINSTALL" : "setup"));

        int errors = 0;
        try
        {
            string installDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "claude-codex-bridge");
            string scriptPath = Path.Combine(installDir, "bridge.ps1");

            string claude = FindExe("claude", new string[] {
                Path.Combine(Home(), @".local\bin\claude.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"npm\claude.cmd") });
            string codex = FindExe("codex", new string[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\OpenAI\Codex\bin\codex.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"npm\codex.cmd") });

            Info("Claude Code : " + (claude ?? "NOT FOUND"));
            Info("Codex CLI   : " + (codex ?? "NOT FOUND"));
            Console.WriteLine();

            if (uninstall)
            {
                if (claude != null) { Step("Removing from Claude Code"); Run(claude, "mcp remove " + ClaudeServerName + " -s user"); Ok("done"); }
                Step("Removing from Codex config");
                string cfg = CodexConfigPath();
                if (File.Exists(cfg))
                {
                    File.Copy(cfg, cfg + ".bak", true);
                    File.WriteAllText(cfg, RemoveTomlBlock(File.ReadAllText(cfg), CodexServerName), new UTF8Encoding(false));
                }
                Ok("done");
                if (File.Exists(scriptPath)) { Step("Deleting " + scriptPath); File.Delete(scriptPath); Ok("done"); }
                Console.WriteLine();
                Ok("Uninstalled. (conversation.log in " + installDir + " was kept)");
            }
            else
            {
                // 1. bridge script
                Step("Installing bridge script to " + scriptPath);
                Directory.CreateDirectory(installDir);
                using (Stream res = Assembly.GetExecutingAssembly().GetManifestResourceStream("bridge.ps1"))
                using (FileStream fs = File.Create(scriptPath)) { res.CopyTo(fs); }
                Ok("done");

                // 2. Claude Code
                if (claude == null) { errors++; Warn("Claude Code not found - install it, then run this setup again."); }
                else
                {
                    Step("Registering '" + ClaudeServerName + "' in Claude Code (user scope)");
                    Run(claude, "mcp remove " + ClaudeServerName + " -s user"); // ignore result
                    RunResult r = Run(claude, "mcp add " + ClaudeServerName + " --scope user -- powershell -NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\" -Self claude");
                    if (r.Code == 0) Ok("done"); else { errors++; Fail("failed: " + r.Output.Trim()); }
                }

                // 3. Codex
                if (codex == null) Warn("Codex CLI not found - adding config anyway; it will work once Codex is installed.");
                Step("Registering '" + CodexServerName + "' in Codex config");
                string cfg = CodexConfigPath();
                Directory.CreateDirectory(Path.GetDirectoryName(cfg));
                string toml = File.Exists(cfg) ? File.ReadAllText(cfg) : "";
                if (toml.Length > 0) File.Copy(cfg, cfg + ".bak", true);
                string body = "command = \"powershell\"\r\n"
                      + "args = [\"-NoProfile\", \"-ExecutionPolicy\", \"Bypass\", \"-File\", '" + scriptPath + "', \"-Self\", \"codex\"]\r\n"
                      + "env_vars = [\"CC_BRIDGE_DEPTH\", \"CC_BRIDGE_MAX_DEPTH\"]\r\n"
                      + "startup_timeout_sec = 30\r\n"
                      + "tool_timeout_sec = 1800\r\n";
                toml = SetTomlTable(toml, "[mcp_servers." + CodexServerName + "]", body);
                File.WriteAllText(cfg, toml, new UTF8Encoding(false));
                Ok("done (" + cfg + ", backup at config.toml.bak)");

                // 4. self-test the server
                Step("Testing the bridge server");
                string test = TestServer(scriptPath);
                if (test == null) Ok("server answers, tools: ask_codex / ask_claude / bridge_log");
                else { errors++; Fail(test); }

                // 5. show status
                Console.WriteLine();
                if (codex != null) { Info("codex mcp list:"); Console.WriteLine(Run(codex, "mcp list").Output); }

                Console.WriteLine();
                if (errors == 0) Ok("All set! Open a NEW claude or codex session and say e.g. \"ask codex to review my code\".");
                else Warn("Finished with " + errors + " problem(s), see above.");
            }
        }
        catch (Exception ex)
        {
            errors++;
            Fail("Error: " + ex.Message);
        }

        if (!noPause)
        {
            Console.WriteLine();
            Console.WriteLine("Press any key to close...");
            try { Console.ReadKey(true); } catch { }
        }
        return errors == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------ helpers
    static string Home() { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); }

    static string CodexConfigPath()
    {
        string ch = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (string.IsNullOrEmpty(ch)) ch = Path.Combine(Home(), ".codex");
        return Path.Combine(ch, "config.toml");
    }

    static string FindExe(string name, string[] fallbacks)
    {
        string path = Environment.GetEnvironmentVariable("PATH") ?? "";
        string[] exts = { ".exe", ".cmd", ".bat" };
        foreach (string dir in path.Split(';'))
        {
            if (dir.Trim().Length == 0) continue;
            foreach (string ext in exts)
            {
                try { string p = Path.Combine(dir.Trim(), name + ext); if (File.Exists(p)) return p; } catch { }
            }
        }
        foreach (string f in fallbacks) if (File.Exists(f)) return f;
        return null;
    }

    // Sets one table's body in place if it exists (sub-tables like per-tool approvals are kept), else appends it.
    static string SetTomlTable(string toml, string header, string body)
    {
        List<string> outLines = new List<string>();
        bool skipping = false, found = false;
        foreach (string raw in toml.Replace("\r\n", "\n").Split('\n'))
        {
            string t = raw.Trim();
            if (t.StartsWith("["))
            {
                skipping = false;
                if (t == header && !found) { found = true; skipping = true; outLines.Add(header); outLines.Add(body.TrimEnd()); outLines.Add(""); continue; }
            }
            if (!skipping) outLines.Add(raw);
        }
        string result = string.Join("\r\n", outLines.ToArray());
        if (!found)
        {
            result = result.TrimEnd();
            if (result.Length > 0) result += "\r\n\r\n";
            result += header + "\r\n" + body;
        }
        return result;
    }

    // Removes [mcp_servers.<name>] and any [mcp_servers.<name>.*] sub-tables.
    static string RemoveTomlBlock(string toml, string name)
    {
        string header = "[mcp_servers." + name + "]";
        string subPrefix = "[mcp_servers." + name + ".";
        List<string> outLines = new List<string>();
        bool skipping = false;
        foreach (string raw in toml.Replace("\r\n", "\n").Split('\n'))
        {
            string t = raw.Trim();
            if (t.StartsWith("["))
                skipping = (t == header || t.StartsWith(subPrefix));
            if (!skipping) outLines.Add(raw);
        }
        return string.Join("\r\n", outLines.ToArray());
    }

    class RunResult { public int Code; public string Output; }

    static RunResult Run(string exe, string arguments)
    {
        ProcessStartInfo psi = new ProcessStartInfo();
        bool isScript = exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || exe.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);
        psi.FileName = isScript ? "cmd.exe" : exe;
        psi.Arguments = isScript ? "/c \"\"" + exe + "\" " + arguments + "\"" : arguments;
        psi.UseShellExecute = false;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.RedirectStandardInput = true;
        psi.CreateNoWindow = true;
        psi.StandardOutputEncoding = Encoding.UTF8;
        psi.StandardErrorEncoding = Encoding.UTF8;
        using (Process p = Process.Start(psi))
        {
            p.StandardInput.Close();
            var o = p.StandardOutput.ReadToEndAsync();
            var e = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(120000)) { try { p.Kill(); } catch { } }
            RunResult r = new RunResult();
            r.Code = p.HasExited ? p.ExitCode : -1;
            r.Output = o.Result + e.Result;
            return r;
        }
    }

    static string TestServer(string scriptPath)
    {
        ProcessStartInfo psi = new ProcessStartInfo("powershell",
            "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\" -Self none");
        psi.UseShellExecute = false;
        psi.RedirectStandardInput = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.CreateNoWindow = true;
        using (Process p = Process.Start(psi))
        {
            var o = p.StandardOutput.ReadToEndAsync();
            var e = p.StandardError.ReadToEndAsync();
            p.StandardInput.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{},\"clientInfo\":{\"name\":\"setup\",\"version\":\"1\"}}}");
            p.StandardInput.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}");
            p.StandardInput.Close();
            if (!p.WaitForExit(60000)) { try { p.Kill(); } catch { } return "server did not respond in 60s"; }
            string outp = o.Result;
            if (outp.Contains("ask_codex") && outp.Contains("ask_claude")) return null;
            return "unexpected server output: " + outp + e.Result;
        }
    }

    static void Title(string s) { Color(ConsoleColor.Cyan, "== " + s + " ==\n"); }
    static void Step(string s)  { Console.Write("  > " + s + " ... "); }
    static void Info(string s)  { Console.WriteLine("  " + s); }
    static void Ok(string s)    { Color(ConsoleColor.Green, s + "\n"); }
    static void Warn(string s)  { Color(ConsoleColor.Yellow, "  ! " + s + "\n"); }
    static void Fail(string s)  { Color(ConsoleColor.Red, s + "\n"); }
    static void Color(ConsoleColor c, string s)
    {
        ConsoleColor old = Console.ForegroundColor;
        Console.ForegroundColor = c; Console.Write(s); Console.ForegroundColor = old;
    }
}
