# claude-codex-bridge

A tiny MCP server that connects **Claude Code** and **OpenAI Codex CLI** so they can talk to each other.
From Claude you can ask Codex something (and see everything Codex did: commands, output, file changes, reasoning, final answer), and from Codex you can ask Claude the same way.

Zero dependencies: it is a single PowerShell script (Windows PowerShell 5.1+). No Node or Python needed.

## Tools

| Tool | Available in | What it does |
|---|---|---|
| `ask_codex` | Claude Code | Runs `codex exec --json` with your prompt, returns Codex's full activity + answer + `session_id` |
| `ask_claude` | Codex | Runs `claude -p --output-format stream-json`, returns Claude's full activity + answer + `session_id` |
| `bridge_log` | both | Shows the shared transcript of every exchange (also saved to `conversation.log`) |

Options for `ask_codex` / `ask_claude`:
- `prompt` (required)
- `session_id` – continue a previous conversation (returned in every reply)
- `cwd` – folder the agent works in
- `model` – model override
- `sandbox` (Codex): `read-only` (default) / `workspace-write` / `danger-full-access`
- `permission_mode` (Claude): `default` (read-only) / `acceptEdits` / `plan` / `bypassPermissions`

## Easy install (Windows)

Requirements: [Claude Code](https://docs.claude.com/en/docs/claude-code) and [Codex CLI](https://github.com/openai/codex), both installed and logged in.

1. Download **`claude-codex-bridge-setup.exe`** from the [latest release](https://github.com/Dookie234/claude-codex-bridge/releases/latest).
2. Double-click it. It installs the bridge to `%LOCALAPPDATA%\claude-codex-bridge`, registers it in **both** Claude Code and Codex, and tests it.
   (Windows SmartScreen may warn because the exe isn't signed: click *More info → Run anyway*.)
3. Open a **new** `claude` or `codex` session and say *"ask codex ..."* / *"ask claude ..."*.

Uninstall: run `claude-codex-bridge-setup.exe --uninstall`.
Build the exe yourself: `powershell -ExecutionPolicy Bypass -File installer\build.ps1` (uses the C# compiler built into Windows).

## Manual setup

1. Clone/download this repo somewhere, e.g. `C:\tools\claude-codex-bridge`.

2. **Add to Claude Code** (all projects):
   ```powershell
   claude mcp add codex-bridge --scope user -- powershell -NoProfile -ExecutionPolicy Bypass -File "C:\tools\claude-codex-bridge\bridge.ps1" -Self claude
   ```
   The server name must be `codex-bridge` (the loop guard depends on it).

3. **Add to Codex** – append to `~/.codex/config.toml` (fix the path):
   ```toml
   [mcp_servers.claude-bridge]
   command = "powershell"
   args = ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "C:\\tools\\claude-codex-bridge\\bridge.ps1", "-Self", "codex"]
   env_vars = ["CC_BRIDGE_DEPTH", "CC_BRIDGE_MAX_DEPTH"]
   startup_timeout_sec = 30
   tool_timeout_sec = 1800
   ```
   The server name must be `claude-bridge`.

4. Open a **new** `claude` or `codex` session and say e.g. *"ask codex to review src/app.py"* or *"ask claude what it thinks of this plan"*.

## Notes

- Each call starts a fresh headless Claude/Codex run (continue it with `session_id`); it does not talk to an already-open window.
- Loop guard: the agent spawned through the bridge can't call back across it. Depth limit via env `CC_BRIDGE_MAX_DEPTH` (default 2).
- Timeout per call: env `CC_BRIDGE_TIMEOUT_SEC` (default 1800).
- Remove: `claude mcp remove codex-bridge -s user` and delete the `[mcp_servers.claude-bridge]` block.
