// MeldTicket40 1.1.0 (SharpPluginLoader 2.0.0, Monster Hunter: World Iceborne 15.23, build 421810)
//
// Melding tickets (Elder Melder): pressing Decide on a ticket row uses min(tickets in the box, MaxTickets) tickets at
// once, without the number selector. The game's own two Yes/No questions still follow. Since 1.1.0 the appraisal box
// that shows the results of such a meld is also gone through (MeldBox.cs, setting BoxAuto; see the end of this comment).
//
// The game (exe offsets for build 421810, see the constants below):
//   uGUIMaka (vtable exe+RvaMakaVtable, slot 4 = GetDTI) owns the ticket list; the list's decide callback (exe+RvaDecide)
//   reads ticket = [gui+0x28FC], computes N = min(GetItemCount(ticket, 1 = box), 40) and queues the number selector.
//   The selector's result runs a small lambda (exe+RvaSelectorLambda) that jumps to SetTicketCount(gui, value+1).
//   SetTicketCount writes the count into the row [gui+0x2904] (rows at +0x87FC, stride 0x14: id +0x8800, type +0x8808,
//   count +0x880C; number of rows +0x884C), clamps it to 40, copies the mode [28F0] into [28F4] and shows the first
//   Yes/No question; Yes -> the second question; Yes -> the tickets are used and the game saves ([A678] = count,
//   byte [2922] = 1); after the save the meld animation (byte [2910] = 1, [2922] = 0) and the draws ([2910] = 0).
//
// What this plugin does:
//   - hooks the decide callback. When every check below passes it does NOT call the original (no selector) and stores
//     one pending item {gui, row, ticket}. Otherwise it calls the original unchanged.
//   - on the next OnUpdate it reads everything again and, if it still holds, calls the game's own
//     SetTicketCount(gui, N) with N = min(GetItemCount(ticket, 1), MaxTickets) computed right then. From there on it is
//     the game's own code: the two questions, the consume, the save, the draws and the results. This plugin never
//     answers a question, never writes game memory itself, and never calls the consume or the draw.
// Checks (in the hook and again right before the call): Enabled; OnUpdate running; hold key (Shift) not held; the start
// bytes of SetTicketCount and GetItemCount unchanged; vtable; alive flag (byte [gui+0xC] & 0xE); gui in sMhGUI's active
// list ([exe+RvaMhGuiPtr]+0x260: count +0x268, data +0x278) and the first uGUIMaka there (the one the game itself would
// use); mode [28F0] == 4 (ticket list; the list cancel sets it to 0); 1 <= rows <= 4; row [2904] < rows; row id == [28FC]
// and one of 2686/2687/2690/2691; row type matches the ticket; the count of EVERY row 0..rows-1 == 0; no meld still
// waiting for the save or the draws ([2922] == 0, [2910] == 0); N > 0.
//   Why every row: the game uses the row at [2904] when the meld is confirmed, not the row SetTicketCount wrote, and it
//   sets that row back to 0 after a meld, a No answer or a cancelled selector. So a count on any row means a meld is
//   being set up (for example through the normal selector, while its questions are still open) or a count was left
//   behind (the cursor moved meanwhile). Such a press goes to the game (the normal selector).
// In the hook also: the press may run on a GUI worker thread; SetTicketCount is still called only from OnUpdate (the
// game thread). If OnUpdate has not run yet, the press goes to the game unchanged (only that press; logged, one chat
// line per session).
// Right before the call also: same row and ticket as at the press, the press at most 5 frames / 1 s old, and OnUpdate on
// the same thread as at the start.
// The pending item is dropped when the hook passes a press to the original, when a check fails or when it is too old.
// After a dropped item, the next press within 10 s opens the normal selector (so a failing check never blocks melding).
// Stopped for the session (one chat line; every later press goes to the game): the start bytes of SetTicketCount or
// GetItemCount changed after loading (another mod hooked them later), or OnUpdate ran on another thread than at the
// start.
// For 10 s after its own SetTicketCount, while that meld is still being set up, saved or drawn, a further Decide on the
// same menu is ignored (neither taken nor passed on): passing it on could open the selector with the box count from
// before the consume.
//
// Safety: hooked only on build 421810 (PE timestamp 0x66D13CB6) with the known start bytes of all three functions and
// the cross-references (decide calls GetItemCount; the selector lambda jumps to SetTicketCount); every read goes through
// ReadProcessMemory; every SharpPluginLoader callback is wrapped in try/catch; game functions are called only on the
// game thread. With WriteLog on, the own log is written to nativePC\plugins\CSharp\MeldTicket40\logs; with WriteLog off
// (the default) no log file or folder is created (BoxDryRun also opens the own log).
//
// The appraisal box (1.1.0, MeldBox.cs). After the draws, the menu shows the results in its appraisal box (results
// +0x88B4 int[40], count +0x8954; box grid widget [gui+0x8FB8], ticket list widget [gui+0x8F90]). Only for a meld whose
// count this plugin set itself (the meld is "armed" right after its own SetTicketCount), and only while BoxAuto is on,
// the plugin then calls, from OnUpdate on the game thread, at most one game function per frame, each time only after the
// box has stayed unchanged with its animation finished for BoxStableFrames frames and BoxStableMs ms, with the menu open
// and in front, no item list window, no Yes/No or message window and no GUI request pending:
//   receive all: the function that Yes in the game's receive list runs (exe+RvaReceiveAll), with the same closure the
//                game builds for it and the answer 0 (Yes). The list window itself is never opened. Only when a strict
//                check proves that every result fits into the item box (per item id: the stack plus the results <= 9999
//                and <= the game's own room for it; every new id needs an empty slot of its box category), and only
//                while the box cursor is on the button row (a press of the player then cannot give a result at the same
//                time). Afterwards all 40 results must be 0; if any is left, nothing more is done on that box: the rest
//                stays in the box and the game shows its own notice. The plugin never sells it; as in the unmodded game
//                the box then closes only when it is empty, so the player has to sell the rest with the game's button.
//   finish:      the box's decide callback (exe+RvaBoxDecide) on the first button, only when all 40 results are 0; the
//                decide's first test (is the box empty) then takes the finish branch.
//   appraise:    only with BoxSkipAppraisal = false, before receiving: the same decide on the first button while the box
//                is not appraised yet (its second test then takes the appraise branch). By default the appraisal is
//                skipped: the results are already final when the box opens; the appraisal only changes what is shown.
// Never: it never sells, never opens the receive list or the sell question, never calls the box decide while the box
// holds results except for the appraise step above, never writes game memory, never answers a question, never touches
// any other meld mode, a meld started through the normal number selector, or a box it did not see open.
// The box is left to the player, exactly as in the unmodded game, when: the strict check fails (not everything fits);
// the hold key is held at any time from the meld to the end of the box; the player presses a box button first (a cell
// received or the box sold by hand, or "receive all" pressed: the item list window opens); the results or the box layout
// do not look as expected; or a check right before a call fails. An appraisal the player starts is not a take-over: the
// plugin waits until it has ended and then receives. A Decide passed to the game, Enabled or BoxAuto
// switched off, the menu closed, or OnUpdate not called for more than 2 s ends the watch of that meld.
// The box part has its own load checks (the SHA-256 of the game code it calls or relies on, start bytes, vtable slots and
// call targets); if one fails, only the box part is off and the ticket part works as before.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using SharpPluginLoader.Core;
using SharpPluginLoader.Core.Configuration;
using SharpPluginLoader.Core.IO;
using SharpPluginLoader.Core.Memory;

namespace MeldTicket40
{
    public class Config : IConfig
    {
        public string Name { get; set; } = "MeldTicket40";
        public string Version { get; set; } = "1";
        // false: every Decide goes to the game unchanged (the normal number selector). Read on every press, so a menu
        // mod can switch it while the game runs.
        public bool Enabled { get; set; } = true;
        // At most this many tickets per meld (1 - 40; the game itself never takes more than 40).
        public int MaxTickets { get; set; } = 40;
        // While this key is held, Decide opens the normal number selector. Held at any time from a meld until its appraisal
        // box closes, it also leaves that box to the player. "Shift", "Ctrl", "Alt", a SharpPluginLoader key name (for
        // example "LeftShift", "F6"), or "" / "None" for no key.
        public string HoldKeyForNormal { get; set; } = "Shift";
        // Chat lines (the game's own chat function): "Using N melding tickets" when the count is set; one line per appraisal
        // box (the results put into the item box, or why the box was left to the player); and a line when the plugin or
        // its appraisal box part stops for safety.
        public bool ChatMessage { get; set; } = true;
        // Language of the chat lines: "en" (English) or "ja" (Japanese). Anything else is English.
        public string Language { get; set; } = "en";
        // Write the own log file (nativePC\plugins\CSharp\MeldTicket40\logs). Off: no log file or folder is created.
        public bool WriteLog { get; set; } = false;
        // After a meld whose count this plugin set, go through the appraisal box: receive everything into the item box
        // when a strict check proves that it all fits, then finish. Never sells. false: the box works as in the unmodded
        // game. Read on every frame, so a menu mod can switch it while the game runs.
        public bool BoxAuto { get; set; } = true;
        // true: receive without the appraisal (the results are already final; the appraisal only changes what the cells
        // show). false: start the game's appraisal first and wait until it has shown the results.
        public bool BoxSkipAppraisal { get; set; } = true;
        // Frames the box must stay unchanged, with its animation finished, before each step (1 - 600).
        public int BoxStableFrames { get; set; } = 12;
        // Milliseconds of the same, on top of BoxStableFrames (0 - 10000). Keeps the wait from getting shorter at a high
        // frame rate.
        public int BoxStableMs { get; set; } = 200;
        // Test aid: every check runs and the own log says "WOULD receive / appraise / finish", but nothing is called (the
        // player goes through the box). Also opens the own log when WriteLog is off.
        public bool BoxDryRun { get; set; } = false;
    }

    public unsafe partial class Plugin : IPlugin
    {
        public string Name => "MeldTicket40";
        public string Author => "LoneWolfYamamoto";
        private const string Ver = "1.1.0";

        // ---------- build 421810 ----------
        private const uint Stamp421810 = 0x66D13CB6;
        private const long RvaDecide = 0x10FB880, RvaSetTicketCount = 0x1100960, RvaGetItemCount = 0x1896DF0;
        private const long RvaMakaVtable = 0x321FA10, RvaMakaGetDti = 0x1106430, RvaSelectorLambda = 0x1E83950;
        private const long RvaMhGuiPtr = 0x51C4640;
        // decide callback: push rdi; sub rsp,50; mov rdi,rcx; mov ecx,[rcx+28FC]; test; je; mov edx,1; mov [rsp+68],rbx;
        // call GetItemCount; mov ebx,eax; mov eax,28; cmp ebx,eax; cmova ebx,eax
        private static readonly byte[] DecideStart =
        {
            0x40, 0x57, 0x48, 0x83, 0xEC, 0x50, 0x48, 0x8B, 0xF9, 0x8B, 0x89, 0xFC, 0x28, 0x00, 0x00, 0x85,
            0xC9, 0x0F, 0x84, 0xB0, 0x00, 0x00, 0x00, 0xBA, 0x01, 0x00, 0x00, 0x00, 0x48, 0x89, 0x5C, 0x24,
            0x68, 0xE8, 0x4A, 0xB5, 0x79, 0x00, 0x8B, 0xD8, 0xB8, 0x28, 0x00, 0x00, 0x00, 0x3B, 0xD8, 0x0F,
            0x47, 0xD8,
        };
        private const int DecideCallAt = 0x21;           // E8 rel32 -> GetItemCount
        private const int DecideMhGuiLoadAt = 0x63;      // 48 8B 0D rel32 -> sMhGUI*
        // SetTicketCount: ... mov eax,[rcx+2904]; mov r14,rcx; lea r8,[rax+rax*4]; mov [rcx+r8*4+880C],edx; ...
        private static readonly byte[] SetCountStart =
        {
            0x4C, 0x89, 0x74, 0x24, 0x20, 0x55, 0x48, 0x8D, 0x6C, 0x24, 0xD0, 0x48, 0x81, 0xEC, 0x30, 0x01,
            0x00, 0x00, 0x8B, 0x81, 0x04, 0x29, 0x00, 0x00, 0x4C, 0x8B, 0xF1, 0x4C, 0x8D, 0x04, 0x80, 0x42,
            0x89, 0x94, 0x81, 0x0C, 0x88, 0x00, 0x00, 0x8B, 0x81, 0x04, 0x29, 0x00, 0x00, 0x48, 0x8D, 0x0C,
        };
        // GetItemCount(int id, int where): push rdi; sub rsp,20; mov edi,ecx; cmp edx,2; jne ...
        private static readonly byte[] GetCountStart =
        {
            0x40, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x8B, 0xF9, 0x83, 0xFA, 0x02, 0x0F, 0x85, 0xA7, 0x00, 0x00, 0x00,
        };
        // the selector's result lambda: mov rax,rcx; mov rcx,[r8]; test rcx,rcx; je; mov edx,[rax+8]; inc edx; jmp rel32
        private static readonly byte[] LambdaStart =
        {
            0x48, 0x8B, 0xC1, 0x49, 0x8B, 0x08, 0x48, 0x85, 0xC9, 0x74, 0x0A, 0x8B, 0x50, 0x08, 0xFF, 0xC2, 0xE9,
        };

        // ---------- uGUIMaka fields ----------
        private const int OffMode = 0x28F0, OffModeCopy = 0x28F4, OffTicket = 0x28FC, OffRow = 0x2904;
        private const int OffAnim = 0x2910, OffWaitSave = 0x2922;
        private const int OffRowId = 0x8800, OffRowType = 0x8808, OffRowCount = 0x880C, OffRows = 0x884C, RowStride = 0x14;
        private const int OffDraws = 0xA678, OffResults = 0x8954;
        private static readonly int[] Tickets = { 2686, 2687, 2690, 2691 };
        private static readonly string[] TypeNames = { "Steel", "Silver", "Gold", "Astral" };
        // chat lines: English, and Japanese for Language "ja"
        private const string ChatFormatEn = "Using {0} melding tickets";
        private const string ChatFormatJa = "錬金チケットを {0} 枚使います";
        private bool Ja => string.Equals(_config?.Language?.Trim(), "ja", StringComparison.OrdinalIgnoreCase);
        private string L(string en, string ja) => Ja ? ja : en;

        // SharpPluginLoader loads plugins into a collectible context. The hook keeps a pointer to our delegate, so this
        // instance (and with it the delegate) is kept alive for good.
        private static GCHandle _keepAlive;
        private Config _config;

        // ---------- safe memory reading ----------
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, IntPtr nSize, out IntPtr lpNumberOfBytesRead);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] private static extern uint MapVirtualKeyW(uint uCode, uint uMapType);
        private static readonly IntPtr Self = GetCurrentProcess();

        private static bool TryRead(long addr, byte[] buf)
        {
            if (addr < 0x10000 || addr > 0x7FFFFFFEFFFF) return false;
            try { return ReadProcessMemory(Self, (IntPtr)addr, buf, (IntPtr)buf.Length, out var n) && (long)n == buf.Length; }
            catch { return false; }
        }
        private static long ReadPtr(long addr) { var b = new byte[8]; return TryRead(addr, b) ? BitConverter.ToInt64(b, 0) : 0; }
        private static bool ReadInt(long addr, out int v) { v = 0; var b = new byte[4]; if (!TryRead(addr, b)) return false; v = BitConverter.ToInt32(b, 0); return true; }
        private static bool BytesAre(long addr, byte[] want, out byte[] got)
        {
            got = new byte[want.Length];
            return TryRead(addr, got) && got.AsSpan().SequenceEqual(want);
        }
        private static long Rel32Target(long insn, int opLen)
        {
            // target of "op rel32" whose rel32 starts at insn + opLen and ends the instruction
            return ReadInt(insn + opLen, out var rel) ? insn + opLen + 4 + rel : 0;
        }

        private long _exe, _exeEnd;
        private bool InExe(long p) => p >= _exe && p < _exeEnd;

        // ---------- own log ----------
        private StreamWriter _w;
        private string _logPath;
        private readonly object _logLock = new();
        private void OpenLog()
        {
            lock (_logLock)
            {
                if (_w != null) return;
                try
                {
                    var exe = Process.GetCurrentProcess().MainModule?.FileName;
                    var root = exe != null ? Path.GetDirectoryName(exe) : Environment.CurrentDirectory;
                    var dir = Path.Combine(root, "nativePC", "plugins", "CSharp", "MeldTicket40", "logs");
                    Directory.CreateDirectory(dir);
                    _logPath = Path.Combine(dir, $"MeldTicket40_{DateTime.Now:yyyy-MM-dd_HHmmss}.log");
                    var fs = new FileStream(_logPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                    _w = new StreamWriter(fs, new UTF8Encoding(false)) { AutoFlush = true };
                }
                catch (Exception e) { _w = null; try { Log.Warn($"[MeldTicket40] could not open its own log file: {e.Message}"); } catch { } }
            }
        }
        private void Write(string s) { lock (_logLock) { try { _w?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{_frame}] {s}"); } catch { } } }

        // ---------- hook ----------
        // The callback is void(uGUIMaka*, int index, widget*); four register arguments are passed through unchanged.
        // Its callers do not use the return value.
        public delegate nint DecideFn(nint gui, nint index, nint widget, nint a4);
        private Hook<DecideFn> _hook;
        private DecideFn _hookFn;
        private volatile DecideFn _original;
        [ThreadStatic] private static bool _inHook;
        private bool _ready;   // all load checks passed and the hook is on

        public PluginData Initialize() => new PluginData();

        public void OnLoad()
        {
            try { Load(); }
            catch (Exception e)
            {
                try { Write($"load error, plugin inactive: {e.GetType().Name}: {e.Message}"); } catch { }
                try { Log.Error($"[MeldTicket40] load error: {e.Message}"); } catch { }
            }
        }

        private void Load()
        {
            if (!_keepAlive.IsAllocated) _keepAlive = GCHandle.Alloc(this, GCHandleType.Normal);

            // config: read, write back (creates the file with defaults on the first run), then take it out of
            // SharpPluginLoader's cache (its unload save would cut the file down to Name and Version)
            bool readOk = true;
            string configNote = null;
            try { _config = ConfigManager.GetConfig<Config>(this) ?? new Config(); }
            catch (Exception e) { readOk = false; _config = new Config(); configNote = $"could not read the config, defaults used: {e.Message}"; }
            if (readOk)
            {
                try { ConfigManager.SaveConfig<Config>(this); }
                catch (Exception e) { configNote = $"could not write MeldTicket40.json, the values read are used: {e.Message}"; }
            }
            // the own log only when WriteLog is on (or for the test aid BoxDryRun)
            if (_config.WriteLog || _config.BoxDryRun) OpenLog();
            if (configNote != null)
            {
                Write(configNote);
                try { Log.Warn($"[MeldTicket40] {configNote}"); } catch { }
            }
            try
            {
                var f = typeof(ConfigManager).GetField("Configs", BindingFlags.NonPublic | BindingFlags.Static);
                if (f?.GetValue(null) is System.Collections.IDictionary d) { var k = Author + ":" + Name; if (d.Contains(k)) d.Remove(k); }
            }
            catch { }
            _lastEnabled = _config.Enabled;

            try
            {
                var m = Process.GetCurrentProcess().MainModule;
                _exe = m?.BaseAddress.ToInt64() ?? 0;
                _exeEnd = _exe + (m?.ModuleMemorySize ?? 0);
            }
            catch { _exe = 0; _exeEnd = 0; }

            uint stamp = 0;
            if (_exe != 0 && ReadInt(_exe + 0x3C, out var lfanew) && lfanew > 0 && lfanew < 0x1000 && ReadInt(_exe + lfanew + 8, out var ts)) stamp = (uint)ts;

            long decide = _exe + RvaDecide, setCount = _exe + RvaSetTicketCount, getCount = _exe + RvaGetItemCount;
            var checks = new List<string>();
            bool ok = _exe != 0;
            void Check(bool c, string what) { checks.Add((c ? "ok " : "FAILED ") + what); if (!c) ok = false; }

            Check(stamp == Stamp421810, $"timestamp 0x{stamp:X8} (want 0x{Stamp421810:X8})");
            bool decideOk = BytesAre(decide, DecideStart, out var decideHead);
            Check(decideOk, "decide callback start bytes" + (decideOk ? "" : ": " + BitConverter.ToString(decideHead)));
            Check(BytesAre(setCount, SetCountStart, out var scHead), "SetTicketCount start bytes" + (scHead.AsSpan().SequenceEqual(SetCountStart) ? "" : ": " + BitConverter.ToString(scHead)));
            Check(BytesAre(getCount, GetCountStart, out var gcHead), "GetItemCount start bytes" + (gcHead.AsSpan().SequenceEqual(GetCountStart) ? "" : ": " + BitConverter.ToString(gcHead)));
            long callTarget = Rel32Target(decide + DecideCallAt, 1);
            Check(callTarget == getCount, $"decide calls GetItemCount (call target 0x{callTarget:X})");
            long lambda = _exe + RvaSelectorLambda;
            long jmpTarget = BytesAre(lambda, LambdaStart, out _) ? Rel32Target(lambda + LambdaStart.Length - 1, 1) : 0;
            Check(jmpTarget == setCount, $"the selector result lambda jumps to SetTicketCount (target 0x{jmpTarget:X})");
            long slot4 = ReadPtr(_exe + RvaMakaVtable + 0x20);
            Check(slot4 == _exe + RvaMakaGetDti, $"uGUIMaka vtable slot 4 (0x{slot4:X})");
            var loadBytes = new byte[3];
            long guiPtrAt = TryRead(decide + DecideMhGuiLoadAt, loadBytes) && loadBytes[0] == 0x48 && loadBytes[1] == 0x8B && loadBytes[2] == 0x0D
                ? Rel32Target(decide + DecideMhGuiLoadAt, 3) : 0;
            Check(guiPtrAt == _exe + RvaMhGuiPtr, $"sMhGUI pointer (decide loads 0x{guiPtrAt:X})");

            _holdVk = ParseKey(_config.HoldKeyForNormal, out _holdName);
            _holdRaw = _config.HoldKeyForNormal;

            // the appraisal box part: its own checks; a failure switches off only that part
            var boxChecks = new List<string>();
            string boxFailure = null;
            bool boxCode = _exe != 0 && stamp == Stamp421810 && BoxLoadChecks(boxChecks, out boxFailure);
            if (_exe == 0 || stamp != Stamp421810) boxFailure = "the exe is not build 421810";

            string state;
            if (!ok)
            {
                state = "hook OFF (a check failed)";
                if (!decideOk && (decideHead[0] == 0xE9 || decideHead[0] == 0xFF))
                {
                    state += " - the decide callback already jumps elsewhere: probably reloaded while the game was running, or another mod hooks it; restart the game";
                    if (_config.ChatMessage) Chat(L("MeldTicket40 is off (its DLL was replaced while the game was running, or another mod changes the same place). Please restart the game.",
                                                   "【錬金】MeldTicket40 は止まっています（ゲームの起動中に入れ替えたか、ほかの MOD が同じ所を変えています）。ゲームを起動し直してください"));
                }
            }
            else
            {
                try
                {
                    _hookFn = OnDecide;
                    var h = Hook.Create<DecideFn>(decide, _hookFn);
                    _original = h.Original;
                    _hook = h;
                    if (!_hook.IsEnabled) _hook.Enable();
                    _ready = _hook.IsEnabled;
                    state = _ready ? "hook ON" : "hook created but not enabled";
                }
                catch (Exception e) { _hook = null; _ready = false; state = $"hook OFF (could not create: {e.GetType().Name}: {e.Message})"; }
            }

            _boxOk = _ready && boxCode;
            if (_boxOk) BoxSetCalls();
            string boxState = _boxOk ? (_config.BoxAuto ? "ready" : "ready, but BoxAuto is off") :
                              !boxCode ? $"OFF ({boxFailure})" : "OFF (the hook is off)";
            var msg = $"loaded {Ver}: exe=0x{_exe:X}-0x{_exeEnd:X}, {state}; Enabled={_config.Enabled}, MaxTickets={_config.MaxTickets} " +
                      $"(used: {MaxNow()}), HoldKeyForNormal='{_config.HoldKeyForNormal}' ({_holdName}, vk 0x{_holdVk:X2}), ChatMessage={_config.ChatMessage}, " +
                      $"Language='{_config.Language}' ({(Ja ? "ja" : "en")}), WriteLog={_config.WriteLog}, log={_logPath}\n    checks: {string.Join("; ", checks)}" +
                      $"\n    box: {boxState}; BoxAuto={_config.BoxAuto}, BoxSkipAppraisal={_config.BoxSkipAppraisal}, BoxStableFrames={_config.BoxStableFrames} " +
                      $"(used: {BoxFramesNow()}), BoxStableMs={_config.BoxStableMs} (used: {BoxMsNow()}), BoxDryRun={_config.BoxDryRun}" +
                      $"\n    box checks: {(boxChecks.Count > 0 ? string.Join("; ", boxChecks) : "not run")}";
            try { Log.Info($"[MeldTicket40] loaded {Ver}, {state}; appraisal box {boxState}"); } catch { }
            if (_ready && !boxCode)
            {
                try { Log.Warn($"[MeldTicket40] appraisal box automation OFF ({boxFailure}); the ticket part works as before"); } catch { }
            }
            Write(msg);
        }

        public void OnUnload()
        {
            try
            {
                Pending p;
                lock (_lock) { p = _pending; _pending = null; }
                Write("unload" + (p != null ? $" (pending press #{p.Id} dropped)" : ""));
                try { if (_arm != null) EndArm("BOX DROPPED: the plugin is unloaded; the box is left to the player"); } catch { }
                // Disable only: the trampoline and our delegate stay callable for anything still running.
                try { _hook?.Disable(); } catch { }
                _ready = false;
                lock (_logLock) { try { _w?.Dispose(); } catch { } _w = null; }
            }
            catch { }
        }

        private nint CallOriginal(nint gui, nint index, nint widget, nint a4)
        {
            var o = _original;
            if (o == null)
            {
                var sw = Stopwatch.StartNew();
                while ((o = _original) == null && sw.ElapsedMilliseconds < 5000) System.Threading.Thread.Sleep(1);
                if (o == null) { Write("original decide callback not available, press dropped"); return 0; }
            }
            return o(gui, index, widget, a4);
        }

        // ---------- state ----------
        private readonly object _lock = new();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private long Ms => _clock.ElapsedMilliseconds;
        private long _frame;                 // OnUpdate count
        private long _lastUpdateMs = -1;     // time of the last OnUpdate
        private int _presses;
        private volatile uint _updateTid;    // thread of the last OnUpdate (0 = none yet)
        private volatile uint _firstUpdateTid; // thread of the first OnUpdate (the game's main thread)
        private volatile bool _threadBlocked; // OnUpdate ran on another thread than a taken press: takeover off for the session
        private volatile bool _codeChanged;  // start bytes of SetTicketCount / GetItemCount changed: takeover off for the session
        private int _stopChat, _threadChat;  // chat lines already queued (0/1)
        private long _passNextUntil;         // after a dropped item: the next press until this time opens the selector
        private bool _lastEnabled;

        private sealed class Pending
        {
            public int Id; public long Gui; public int Row, Ticket, Type, Have; public long Frame, Ms; public uint Thread;
        }
        private Pending _pending;

        // our own last SetTicketCount (busy guard and the watch)
        private long _setGui; private int _setRow, _setN; private long _setMs = -1;
        private long _watchUntil; private string _watchLast;

        private int MaxNow() => Math.Clamp(_config?.MaxTickets ?? 40, 1, 40);

        // ---------- hold key ----------
        private int _holdVk; private string _holdName = "none"; private string _holdRaw;

        private int ParseKey(string s, out string name)
        {
            name = "none";
            var t = (s ?? "").Trim();
            if (t.Length == 0 || t.Equals("none", StringComparison.OrdinalIgnoreCase) || t.Equals("off", StringComparison.OrdinalIgnoreCase)) return 0;
            if (t.Equals("shift", StringComparison.OrdinalIgnoreCase)) { name = "Shift (either)"; return 0x10; }
            if (t.Equals("ctrl", StringComparison.OrdinalIgnoreCase) || t.Equals("control", StringComparison.OrdinalIgnoreCase)) { name = "Ctrl (either)"; return 0x11; }
            if (t.Equals("alt", StringComparison.OrdinalIgnoreCase)) { name = "Alt (either)"; return 0x12; }
            if (Enum.TryParse(t, true, out Key k) && Enum.IsDefined(typeof(Key), k) && !int.TryParse(t, out _))
            {
                int vk = VkOf(k);
                if (vk > 0 && vk < 256) { name = k.ToString(); return vk; }
            }
            Write($"unknown HoldKeyForNormal '{s}', Shift is used");
            name = "Shift (either; the configured key was not understood)";
            return 0x10;
        }

        // SharpPluginLoader's Key is a DirectInput scan code
        private static int VkOf(Key k)
        {
            int sc = (int)k;
            if (sc >= 59 && sc <= 68) return 0x70 + (sc - 59);   // F1-F10
            if (sc == 87) return 0x7A;                           // F11
            if (sc == 88) return 0x7B;                           // F12
            try
            {
                uint code = (uint)(sc & 0x7F) | ((sc & 0x80) != 0 ? 0xE000u : 0u);
                return (int)MapVirtualKeyW(code, 3); // MAPVK_VSC_TO_VK_EX
            }
            catch { return 0; }
        }

        private bool HoldKeyDown()
        {
            var raw = _config.HoldKeyForNormal;
            if (!string.Equals(raw, _holdRaw, StringComparison.Ordinal))
            {
                _holdRaw = raw;
                _holdVk = ParseKey(raw, out _holdName);
                Write($"HoldKeyForNormal changed to '{raw}' ({_holdName}, vk 0x{_holdVk:X2})");
            }
            if (_holdVk == 0) return false;
            try { return (GetAsyncKeyState(_holdVk) & 0x8000) != 0; } catch { return false; }
        }

        // ---------- reading the melding menu ----------
        private sealed class Snap
        {
            public long Vtable; public byte Flags; public bool Active, FirstMaka; public int ActiveCount, ActiveIndex;
            public int Mode, ModeCopy, Ticket, Row, Rows, RowId, RowType, RowCount, Draws, Results; public byte Anim, WaitSave;
            public bool RowRead;
            public bool CountsRead; public readonly int[] Counts = new int[4];   // count +0x880C of rows 0..Rows-1
            private string CountsText()
            {
                if (!CountsRead) return "unreadable";
                var sb = new StringBuilder();
                for (int r = 0; r < Rows; r++) { if (r > 0) sb.Append(','); sb.Append(Counts[r]); }
                return sb.ToString();
            }
            public override string ToString() =>
                $"vt=0x{Vtable:X} flags=0x{Flags:X2} active={(Active ? $"yes #{ActiveIndex}/{ActiveCount}{(FirstMaka ? "" : " NOT FIRST")}" : $"no ({ActiveCount})")} " +
                $"mode[28F0]={Mode} [28F4]={ModeCopy} ticket[28FC]={Ticket} row[2904]={Row} rows[884C]={Rows} " +
                (RowRead ? $"row id={RowId} type={RowType} count={RowCount} " : "row unreadable ") +
                $"counts[{CountsText()}] [2922]={WaitSave} [2910]={Anim} [A678]={Draws} [8954]={Results}";
        }

        private Snap Read(long gui)
        {
            var s = new Snap();
            var head = new byte[0x10];
            if (!TryRead(gui, head)) return null;
            s.Vtable = BitConverter.ToInt64(head, 0);
            s.Flags = head[0xC];
            var b = new byte[0x40];
            if (!TryRead(gui + OffMode, b)) return null;
            s.Mode = BitConverter.ToInt32(b, OffMode - OffMode);
            s.ModeCopy = BitConverter.ToInt32(b, OffModeCopy - OffMode);
            s.Ticket = BitConverter.ToInt32(b, OffTicket - OffMode);
            s.Row = BitConverter.ToInt32(b, OffRow - OffMode);
            s.Anim = b[OffAnim - OffMode];
            s.WaitSave = b[OffWaitSave - OffMode];
            if (!ReadInt(gui + OffRows, out s.Rows)) return null;
            ReadInt(gui + OffDraws, out s.Draws);
            ReadInt(gui + OffResults, out s.Results);
            if (s.Row >= 0 && s.Row < 4)
            {
                long r = gui + (long)s.Row * RowStride;
                s.RowRead = ReadInt(r + OffRowId, out s.RowId) & ReadInt(r + OffRowType, out s.RowType) & ReadInt(r + OffRowCount, out s.RowCount);
            }
            if (s.Rows >= 1 && s.Rows <= 4)
            {
                // the counts of all rows in one read: row r's count is at +0x880C + r * 0x14
                var c = new byte[(s.Rows - 1) * RowStride + 4];
                if (TryRead(gui + OffRowCount, c))
                {
                    for (int r = 0; r < s.Rows; r++) s.Counts[r] = BitConverter.ToInt32(c, r * RowStride);
                    s.CountsRead = true;
                }
            }
            ActiveList(gui, s);
            return s;
        }

        // sMhGUI's active GUI objects (the list the game itself searches for the melding menu): MtArray at +0x260
        private void ActiveList(long gui, Snap s)
        {
            long mh = ReadPtr(_exe + RvaMhGuiPtr);
            if (mh == 0 || !ReadInt(mh + 0x268, out var n) || n <= 0 || n > 4096) { s.ActiveCount = -1; return; }
            s.ActiveCount = n;
            long data = ReadPtr(mh + 0x278);
            var arr = new byte[n * 8];
            if (data == 0 || !TryRead(data, arr)) { s.ActiveCount = -1; return; }
            long makaVt = _exe + RvaMakaVtable;
            bool earlier = false;
            for (int i = 0; i < n; i++)
            {
                long p = BitConverter.ToInt64(arr, i * 8);
                if (p == gui) { s.Active = true; s.ActiveIndex = i; s.FirstMaka = !earlier; return; }
                if (p != 0 && ReadPtr(p) == makaVt) earlier = true;
            }
        }

        // null = all good; otherwise the reason
        private string Bad(Snap s, int expectRow, int expectTicket)
        {
            if (s == null) return "could not read the melding menu";
            if (s.Vtable != _exe + RvaMakaVtable) return $"not the melding menu (vtable 0x{s.Vtable:X})";
            if ((s.Flags & 0xE) == 0) return $"menu not alive (flag byte 0x{s.Flags:X2})";
            if (!s.Active) return s.ActiveCount < 0 ? "could not read the active GUI list" : "menu not among the active GUI objects";
            if (!s.FirstMaka) return "another melding menu comes first in the active GUI list";
            if (s.Mode != 4) return $"mode [28F0] = {s.Mode}, not the ticket list (4)";
            if (s.Rows < 1 || s.Rows > 4) return $"number of rows [884C] = {s.Rows}";
            if (s.Row < 0 || s.Row >= s.Rows) return $"row [2904] = {s.Row} out of range";
            if (expectRow >= 0 && s.Row != expectRow) return $"the cursor moved (row {expectRow} -> {s.Row})";
            int type = Array.IndexOf(Tickets, s.Ticket);
            if (type < 0) return $"ticket id [28FC] = {s.Ticket} is not a melding ticket";
            if (expectTicket != 0 && s.Ticket != expectTicket) return $"the ticket changed ({expectTicket} -> {s.Ticket})";
            if (!s.RowRead) return "could not read the row";
            if (s.RowId != s.Ticket) return $"row id {s.RowId} differs from [28FC] {s.Ticket}";
            if (s.RowType != type) return $"row type {s.RowType} does not match ticket {s.Ticket} (type {type})";
            if (s.RowCount != 0) return $"the row already has a count ({s.RowCount})";
            // TicketMeldConfirm uses the row at [2904] when it runs: a count on ANY row means a meld is being set up
            // (or a count was left behind), so the press must not set a second count
            if (!s.CountsRead) return "could not read the counts of the rows";
            for (int r = 0; r < s.Rows; r++)
                if (s.Counts[r] != 0) return $"row {r} has a count ({s.Counts[r]}): a meld is being set up, or a count was left behind";
            if (s.WaitSave != 0 || s.Anim != 0) return $"a meld is still waiting for the save or the draws ([2922]={s.WaitSave}, [2910]={s.Anim})";
            return null;
        }

        // null = the start bytes of the two called functions are still the ones checked at load; otherwise what changed
        private string CalledCodeChanged()
        {
            if (!BytesAre(_exe + RvaSetTicketCount, SetCountStart, out var a)) return "the start bytes of SetTicketCount are now " + BitConverter.ToString(a);
            if (!BytesAre(_exe + RvaGetItemCount, GetCountStart, out var b)) return "the start bytes of GetItemCount are now " + BitConverter.ToString(b);
            return null;
        }

        // one chat line per session when the takeover stops for the session
        private void StopChat()
        {
            if (System.Threading.Interlocked.Exchange(ref _stopChat, 1) != 0) return;
            if (_config != null && _config.ChatMessage) Chat(L("MeldTicket40 stopped for safety until the game is restarted. Decide opens the normal number selector.",
                                                                 "【錬金】MeldTicket40 は安全のため、この起動のあいだ止まりました。いつもの枚数選びになります"));
        }

        private int GameGetItemCount(int id) => ((delegate* unmanaged<int, int, int>)(_exe + RvaGetItemCount))(id, 1);
        private void GameSetTicketCount(long gui, int n) => ((delegate* unmanaged<nint, int, void>)(_exe + RvaSetTicketCount))((nint)gui, n);

        // ---------- the press ----------
        private enum Verdict { Pass, Take, Ignore }

        private nint OnDecide(nint gui, nint index, nint widget, nint a4)
        {
            if (_inHook) return CallOriginal(gui, index, widget, a4);
            Verdict v = Verdict.Pass;
            _inHook = true;
            try { v = Judge(gui, (int)(long)index); }
            catch (Exception e) { v = Verdict.Pass; try { Error($"error while judging the press, passed to the game: {e.GetType().Name}: {e.Message}"); } catch { } }
            finally { _inHook = false; }
            if (v != Verdict.Pass) return 0;
            // a meld set up through the normal selector is the game's own: the appraisal box part lets go of its meld
            System.Threading.Interlocked.Increment(ref _passedPresses);
            try { Drop("the press went to the game"); } catch { }
            return CallOriginal(gui, index, widget, a4);
        }

        private Verdict Judge(long gui, int index)
        {
            long now = Ms;
            int id = ++_presses;
            uint tid = GetCurrentThreadId();
            uint updateTid = _updateTid;
            string head = $"DECIDE #{id} gui=0x{gui:X} index={index} thread={tid} (last update thread {updateTid})";
            Verdict Pass(string why) { Write($"{head}\n    -> passed to the game (normal selector): {why}"); return Verdict.Pass; }

            if (!_ready) return Pass("hook not ready");
            if (!_config.Enabled) return Pass("Enabled is off");
            if (_threadBlocked) return Pass("an earlier update ran on another thread than the press; the takeover is off for this session");
            if (_codeChanged) return Pass("the start bytes of SetTicketCount or GetItemCount changed after loading; the takeover is off for this session");
            if (_lastUpdateMs < 0 || now - _lastUpdateMs > 500) return Pass($"OnUpdate is not running (last {(_lastUpdateMs < 0 ? "never" : (now - _lastUpdateMs) + " ms ago")}; events muted by a menu mod?)");
            if (HoldKeyDown()) return Pass($"{_holdName} is held");

            var s = Read(gui);
            head += "\n    " + (s?.ToString() ?? "(menu unreadable)");

            // our own meld on this menu still being set up, saved or drawn: ignore the press
            if (s != null && gui == _setGui && _setMs >= 0 && now - _setMs < 10000)
            {
                int c = -1;
                if (_setRow >= 0 && _setRow < 4) ReadInt(gui + (long)_setRow * RowStride + OffRowCount, out c);
                if (c != 0 || s.WaitSave != 0 || s.Anim != 0)
                {
                    Write($"{head}\n    -> IGNORED: the meld of {_setN} set {now - _setMs} ms ago is still running (row {_setRow} count {c}, [2922]={s.WaitSave}, [2910]={s.Anim})");
                    return Verdict.Ignore;
                }
            }

            var bad = Bad(s, -1, 0);
            if (bad != null) return Pass(bad);

            // The list's decide may run on a GUI worker thread, while the game itself runs SetTicketCount later on the main
            // thread, the thread OnUpdate runs on. So a press on another thread is taken; SetTicketCount is still called
            // only from OnUpdate. OnUpdate must have run.
            if (updateTid == 0)
            {
                if (System.Threading.Interlocked.Exchange(ref _threadChat, 1) == 0 && _config.ChatMessage)
                    Chat(L("MeldTicket40: for safety, this press opened the normal number selector (the reason is in the log when WriteLog is on).",
                           "【錬金】MeldTicket40：安全のため、この決定はいつもの枚数選びにしました（理由は、WriteLog が true のとき記録に出ます）"));
                return Pass($"the press runs on thread {tid}, the last update ran on thread {updateTid} (only this press)");
            }

            // another mod may have hooked a function this plugin calls after it was loaded: stop for the session
            // (checked before GetItemCount is called below)
            var changed = CalledCodeChanged();
            if (changed != null)
            {
                _codeChanged = true;
                StopChat();
                return Pass($"{changed} (another mod hooked it after loading?); the takeover is off for this session");
            }

            if (_passNextUntil != 0 && now < _passNextUntil) { _passNextUntil = 0; return Pass("the last takeover was dropped, so this press opens the normal selector"); }
            _passNextUntil = 0;

            int have = GameGetItemCount(s.Ticket);
            if (have <= 0) return Pass($"GetItemCount({s.Ticket}, box) = {have} (the game opens nothing either)");
            if (have > 100000) return Pass($"GetItemCount({s.Ticket}, box) = {have} is not plausible");

            var p = new Pending
            {
                Id = id, Gui = gui, Row = s.Row, Ticket = s.Ticket, Type = Array.IndexOf(Tickets, s.Ticket), Have = have,
                Frame = _frame, Ms = now, Thread = tid,
            };
            Pending old;
            lock (_lock) { old = _pending; _pending = p; }
            Write($"{head}\n    -> TAKEN: {TypeNames[p.Type]} ticket {p.Ticket}, {have} in the box; the count is set on the next update" +
                  (old != null ? $" (replaces pending press #{old.Id})" : ""));
            return Verdict.Take;
        }

        private void Drop(string why)
        {
            Pending p;
            lock (_lock) { p = _pending; _pending = null; }
            if (p != null) Write($"pending press #{p.Id} dropped: {why}");
        }

        // ---------- every frame ----------
        public void OnUpdate(float deltaTime)
        {
            long gap = 0;   // ms since the previous OnUpdate (0 on the first)
            try
            {
                _frame++;
                long now = Ms;
                if (_lastUpdateMs >= 0) gap = now - _lastUpdateMs;
                _lastUpdateMs = now;
                _updateTid = GetCurrentThreadId();
                if (_firstUpdateTid == 0) _firstUpdateTid = _updateTid;
            }
            catch { }
            try
            {
                if (_config != null && _config.Enabled != _lastEnabled)
                {
                    _lastEnabled = _config.Enabled;
                    Write($"Enabled is now {_lastEnabled} (menu mod or config)");
                    if (!_lastEnabled) Drop("Enabled was switched off");
                }
            }
            catch { }
            // the chat line queued by RunPending is shown on the next frame, after the count is set
            try { RunChat(); } catch (Exception e) { Error($"chat error: {e.GetType().Name}: {e.Message}"); }
            try { RunPending(); }
            catch (Exception e)
            {
                Error($"error while setting the count: {e.GetType().Name}: {e.Message}");
                try { Drop("error"); _passNextUntil = Ms + 10000; } catch { }
            }
            try { Watch(); } catch { }
            // the appraisal box of the own meld (MeldBox.cs); an error stops the automation of that box
            try { BoxTick(gap); }
            catch (Exception e)
            {
                Error($"error in the appraisal box part: {e.GetType().Name}: {e.Message}");
                try { BoxError(e); } catch { }
            }
        }

        // An error caught in OnUpdate or in the hook: the own log (when on) and the SharpPluginLoader log, the first 3 times
        // and then every 100th time only. The hook may run on a GUI worker thread, so the counter is thread-safe; this
        // never throws.
        private int _errors;
        private void Error(string msg)
        {
            int n = System.Threading.Interlocked.Increment(ref _errors);
            if (n > 3 && n % 100 != 0) return;
            try { Write($"{msg} (error #{n})"); } catch { }
            try { Log.Warn($"[MeldTicket40] {msg} (error #{n})"); } catch { }
        }

        private void RunPending()
        {
            Pending p;
            lock (_lock)
            {
                p = _pending;
                if (p == null || _frame <= p.Frame) return;
                _pending = null;
            }
            long now = Ms;
            uint tid = GetCurrentThreadId();
            string head = $"UPDATE for press #{p.Id}: {_frame - p.Frame} frames / {now - p.Ms} ms later, thread {tid}";
            void Dropped(string why, bool passNext)
            {
                if (passNext) _passNextUntil = now + 10000;
                Write($"{head}\n    -> DROPPED, nothing called: {why}" + (passNext ? " (the next press within 10 s opens the normal selector)" : ""));
            }

            if (_frame - p.Frame > 5 || now - p.Ms > 1000) { Dropped("the press is too old", true); return; }
            if (!_ready || _config == null || !_config.Enabled) { Dropped("Enabled is off", false); return; }
            if (HoldKeyDown()) { Dropped($"{_holdName} is held right before the call", true); return; }
            if (_firstUpdateTid != 0 && tid != _firstUpdateTid)
            {
                // OnUpdate itself moved to another thread than at the start: SetTicketCount may no longer run on the
                // game's main thread, so the takeover is off for the session
                _threadBlocked = true;
                Dropped($"this update runs on thread {tid}, OnUpdate ran on thread {_firstUpdateTid} at the start; the takeover is off for this session", false);
                StopChat();
                return;
            }
            var changed = CalledCodeChanged();
            if (changed != null)
            {
                // patched between the press and this update; Judge passes every later press because of _codeChanged
                _codeChanged = true;
                Dropped($"{changed} (another mod hooked it after loading?); the takeover is off for this session", false);
                StopChat();
                return;
            }
            var s = Read(p.Gui);
            head += "\n    " + (s?.ToString() ?? "(menu unreadable)");
            var bad = Bad(s, p.Row, p.Ticket);
            if (bad != null) { Dropped(bad, true); return; }

            int have = GameGetItemCount(p.Ticket);
            int max = MaxNow();
            int n = Math.Min(have, max);
            string count = $"GetItemCount({p.Ticket}, box) = {have}" + (have != p.Have ? $" (was {p.Have} at the press)" : "") + $", MaxTickets {max} -> N = {n}";
            if (n <= 0) { Dropped(count, true); return; }

            Write($"{head}\n    {count}\n    -> CALL SetTicketCount(0x{p.Gui:X}, {n})");
            _actedFrame = _frame;
            GameSetTicketCount(p.Gui, n);
            var after = Read(p.Gui);
            bool good = after != null && after.RowRead && after.RowCount == n && after.ModeCopy == 4;
            Write($"    after the call: {(after?.ToString() ?? "(menu unreadable)")}" +
                  (good ? " - row count and [28F4] as expected" : " - WARNING: row count or [28F4] not as expected"));
            _setGui = p.Gui; _setRow = p.Row; _setN = n; _setMs = Ms;
            _watchUntil = _setMs + 30000; _watchLast = null;
            if (_config.ChatMessage) Chat(string.Format(L(ChatFormatEn, ChatFormatJa), n));
            // the appraisal box of this meld (MeldBox.cs)
            try { BoxArm(p.Gui, p.Row, p.Ticket, n, good); }
            catch (Exception e) { _arm = null; Error($"error while arming the appraisal box (the box is left to the player): {e.GetType().Name}: {e.Message}"); }
        }

        // For 30 s after our own call: log every change of the meld state (reads only)
        private void Watch()
        {
            if (_watchUntil == 0) return;
            long now = Ms;
            if (now > _watchUntil) { _watchUntil = 0; Write("watch ended (30 s)"); return; }
            var s = Read(_setGui);
            if (s == null || s.Vtable != _exe + RvaMakaVtable) { _watchUntil = 0; Write("watch ended: the melding menu is gone"); return; }
            int rowCount = -1;
            if (_setRow >= 0 && _setRow < 4) ReadInt(_setGui + (long)_setRow * RowStride + OffRowCount, out rowCount);
            var line = $"mode[28F0]={s.Mode} [28F4]={s.ModeCopy} row {_setRow} count={rowCount} [2922]={s.WaitSave} [2910]={s.Anim} [A678]={s.Draws} [8954]={s.Results} active={s.Active}";
            if (line == _watchLast) return;
            _watchLast = line;
            Write($"WATCH +{now - _setMs} ms: {line}");
        }

        // ---------- chat (the game's own chat function, UTF-8 text) ----------
        private readonly Queue<string> _chat = new();
        private void Chat(string t) { lock (_lock) { if (_chat.Count < 8) _chat.Enqueue(t); } }
        private static IntPtr _displayMessage = IntPtr.Zero;
        private static bool _searched;
        private readonly List<IntPtr> _texts = new();   // kept for a while: the game may read the text later

        private void RunChat()
        {
            string t = null;
            lock (_lock) { if (_chat.Count > 0) t = _chat.Dequeue(); }
            if (t == null) return;
            bool shown = ShowChat(t);
            Write(shown ? "chat: " + t : "chat could not be shown: " + t);
        }

        private bool ShowChat(string text)
        {
            if (!_searched)
            {
                _searched = true;
                try
                {
                    var t = typeof(Gui).Assembly.GetType("SharpPluginLoader.Core.Memory.AddressRepository");
                    var m = t?.GetMethod("Get", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(string) }, null);
                    if (m != null) _displayMessage = (IntPtr)(nint)m.Invoke(null, new object[] { "Gui:DisplayMessage" });
                }
                catch (Exception e) { Write($"could not find Gui:DisplayMessage: {e.Message}"); }
                Write($"Gui:DisplayMessage at 0x{_displayMessage.ToInt64():X}");
                if (_displayMessage == IntPtr.Zero || !InExe(_displayMessage.ToInt64()))
                {
                    try { Log.Warn("[MeldTicket40] the game's chat function was not found, so no chat lines are shown (melding works the same)"); } catch { }
                }
            }
            if (_displayMessage == IntPtr.Zero || !InExe(_displayMessage.ToInt64())) return false;
            var chat = SingletonManager.GetSingleton("sChat");
            if (chat == null || chat.Instance == 0) return false;
            var bytes = Encoding.UTF8.GetBytes(text + "\0");
            var mem = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, mem, bytes.Length);
            _texts.Add(mem);
            if (_texts.Count > 20) { Marshal.FreeHGlobal(_texts[0]); _texts.RemoveAt(0); }
            var f = (delegate* unmanaged<nint, nint, float, uint, byte, void>)_displayMessage;
            f(chat.Instance, mem, 0f, 0u, 0);
            return true;
        }
    }
}
