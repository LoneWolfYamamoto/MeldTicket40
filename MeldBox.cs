// MeldTicket40 1.1.0: the appraisal box part (see the header of Plugin.cs for what it does and never does).
//
// The box is a panel of the melding menu (uGUIMaka). In the ticket meld ([28F0] == [28F4] == 4) it opens at the end of
// the draws: results +0x88B4 int[40] (item ids, final at this point), count +0x8954, box grid widget [gui+0x8FB8] with its
// input lock byte +0x173 = 0, ticket list widget [gui+0x8F90] with +0x173 = 1 (locked while the box is open).
// Grid: section ends at +0x500 (first index of the button row) and +0x504; cells +0x1D8.
// Flags (bytes): +0x2917 not appraised yet; +0x2914, +0x2918, +0x2919, +0x2920, +0x2921 the appraisal steps; +0x2911,
// +0x2912, +0x2913 one-time steps of the menu update; +0xA200 a queued animation is pending.
// Sub-states: S1 not appraised, S2 appraising, S3 appraised, S4 empty (all 40 results 0: the game's own is-empty test).
// The box decide (gui, index, cell) on an index of the button row tests, in this order: empty -> finish; not appraised
// -> appraise; any result fits and first button -> open the receive list; otherwise the sell question. So this plugin
// calls it only on an empty box (finish) or, with BoxSkipAppraisal = false, on a box that is not appraised yet.
// On an index of the result cells the same decide gives that one result to the item box; the player's press uses the
// grid's input cursor +0x274 as the index. Receive-all is called only while that cursor is on the button row.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using SharpPluginLoader.Core;

namespace MeldTicket40
{
    public unsafe partial class Plugin
    {
        // ---------- build 421810: the appraisal box ----------
        private const long RvaBoxDecide = 0x10FE780;          // the box grid's decide callback (gui, index, cell); called (finish, appraise)
        private const long RvaReceiveAll = 0x10FABA0;         // what Yes in the receive list runs (closure, unused, int* answer); called
        private const long RvaReceiveCallableVt = 0x32207C8;  // vtable of that closure (slot 2 = RvaReceiveAll; +8 = the menu)
        private const long RvaGiveResults = 0x1106D70;        // gives every result to the item box (called by RvaReceiveAll)
        private const long RvaIsEmpty = 0x1106670;            // "all results are 0" (the decide's first test; BoxSnap.Empty reads the same)
        private const long RvaAnyFits = 0x1106610;            // "any result fits" (button labels)
        private const long RvaMakaUpdate = 0x1111730;         // uGUIMaka per-frame update (vtable slot 81)
        private const long RvaListLambda = 0x10FB090;         // fills the receive list and builds the closure (vtable RvaListLambdaVt slot 2)
        private const long RvaListLambdaVt = 0x3220C48;
        private const long RvaSectionOf = 0xB78910;           // grid: the section of an index (0 for an index past every bound)
        private const long RvaSectionStart = 0xB7CE00;        // grid: the first index of a section ([grid+0x4FC+4k])
        private const long RvaAnimDoneTest = 0x2353C00;       // "current GUI animation finished" (AnimDone does the same with own reads)
        private const long RvaAnimGetter = 0x49F570;          // uGUIMaka vtable slot 59, the current animation getter
        private const long RvaBoxRoom = 0x1897090;            // room in the item box for (id, 1); called by the box check
        private const long RvaBoxCategory = 0x1897610;        // item box category of an id; called by the box check
        private const long RvaBoxFinish = 0x1109020;          // closes the box (called by the box decide when empty); only checked
        private const long RvaGiveItem = 0x18951E0;           // puts one item into the item box (called by RvaGiveResults); only checked
        private const long RvaListOpen = 0x10F80D0;           // opens the receive list; only its call site in the decide is checked, never called
        private const long RvaRewardsListVt = 0x2FAD8F0;      // uGUIRewardsList, the item list window of "receive all"
        private const long RvaRewardsListGetDti = 0x556520;
        private const long RvaUserData = 0x5013950;           // sUserData*

        // ---------- uGUIMaka fields of the box ----------
        private const int OffGuiPhase = 0x1D04, OffFlags2298 = 0x2298, OffInputFlags = 0x229C, OffInput1 = 0x22C1, OffInput2 = 0x22C2;
        private const int OffBoxCursor = 0x290C, OffFlagBlock = 0x2910, FlagBlockLen = 0x14;   // bytes +0x2910..+0x2923
        private const int OffIds = 0x88B4, IdsLen = 0xA4;                                       // int[40], then the count +0x8954
        private const int OffTicketList = 0x8F90, OffBoxGrid = 0x8FB8, OffQueuedAnim = 0xA1F8, OffAnimPending = 0xA200;
        private const int GridLock = 0x173, GridCells = 0x1D8, GridSec0End = 0x500, GridSec1End = 0x504;
        private const int GridCursorA = 0x230, GridCursorB = 0x274, GridButtons = 0x3F0;

        // ---------- sMhGUI fields ----------
        private const int GuiReqCount = 0xBD68;               // qword: queued GUI open requests (the item list window)
        private const int GuiMsgReqCount = 0x8F60;            // qword: queued Yes/No / message requests
        private const int GuiMsgBusy = 0x146C0;               // byte: the message window has a queued or open message
        private const int GuiMsgWindow = 0x13D60;             // the system message window (only read for the log)

        private const long GapMs = 2000;                      // OnUpdate not called for longer: the watched meld is let go

        // A piece of game code this part calls or relies on, checked at load. Short start patterns are compared byte for
        // byte; longer ranges by the SHA-256 hash of the same range, so the plugin does not carry those bytes.
        private sealed class Code
        {
            public readonly string Name;
            public readonly long Rva;
            private readonly byte[] _bytes;    // the expected bytes, or null when the range is checked by its hash
            private readonly int _length;
            private readonly byte[] _sha256;

            public Code(string name, long rva, byte[] bytes) { Name = name; Rva = rva; _bytes = bytes; _length = bytes.Length; }

            public Code(string name, long rva, int length, string sha256)
            {
                Name = name; Rva = rva; _length = length; _sha256 = Convert.FromHexString(sha256);
            }

            // true when the code at exe + Rva is as expected; "found" says what is there (for the log)
            public bool Matches(long exe, out string found)
            {
                var b = new byte[_length];
                if (!TryRead(exe + Rva, b)) { found = "cannot be read"; return false; }
                if (_bytes != null)
                {
                    found = BitConverter.ToString(b);
                    return b.AsSpan().SequenceEqual(_bytes);
                }
                var h = SHA256.HashData(b);
                found = "SHA-256 " + Convert.ToHexString(h);
                return h.AsSpan().SequenceEqual(_sha256);
            }
        }

        private static byte[] Hex(string s) => Convert.FromHexString(s.Replace(" ", ""));

        private static readonly Code[] BoxCode =
        {
            // whole functions (the decide: its branch order; the receive confirm: it only gives the results and refreshes)
            new("box decide", RvaBoxDecide, 1146, "E9FD00E67FB3F8FB3306AAC4E2CE4397EED6770A031F059152A94197EE300921"),
            new("receive-all confirm", RvaReceiveAll, 430, "D85F01CB8A97119139342D561BF0E2850E433FB660F99BD2070D3C1A2D82EF4A"),
            new("give the results to the item box", RvaGiveResults, 446, "8D6189B21528E46C4AE1C6F9DD9A2EC8E38A1B3737BDE19C077A7D498FBD5BB1"),
            new("is-empty test", RvaIsEmpty, 106, "0478AC95700EFA51881298930C6E377C86B801D19CC3C53D7F2203DBBD6718EF"),
            new("any-fits test", RvaAnyFits, 95, "F900C5DF1B502E8EC56066ADFD090912E7BAC5EC443370F6A496D952431671EA"),
            new("melding menu update", RvaMakaUpdate, 1037, "DE1549A29528E6CBD8B8725B771B7272A454EE7BDFC0538560C410E592BE9E41"),
            new("receive list lambda", RvaListLambda, 185, "8B314707A50C918C8A436A728DB112AD4450DB0842B9964DF9A14DEA241CCE00"),
            new("grid: section of an index", RvaSectionOf, 34, "21EBEDDAB15A2DAE77E15C45F7F9C9460264AA89538E79A24F04554593E1712A"),
            new("grid: first index of a section", RvaSectionStart, 18, "C2FA7E87E9954DA0AF0C7A3C0897E2E844AA00305FE8D5D6CF7B03EEFD9DCA4C"),
            // the decision part of the animation finished test (AnimDone does the same test with its own reads)
            new("animation finished test", RvaAnimDoneTest, 140, "665CFE7A505F8C41AE024907BD3256B2136A12AE352DCE312A118087152F70F7"),
            // start bytes
            new("box room", RvaBoxRoom, Hex("89 4C 24 08 53 55 57 41 56 48 83 EC 38 8B DA E8 6C 05 00 00")),
            new("box category", RvaBoxCategory, Hex("40 53 48 83 EC 20 8B D9 85 C9 74 30 83 F9 FF 74 2B")),
            new("animation getter", RvaAnimGetter, Hex("48 8B 81 E0 02 00 00 C3")),
            new("box finish", RvaBoxFinish, Hex("48 89 5C 24 18 55 56 57 41 56 41 57 48 8D 6C 24")),
            new("give item", RvaGiveItem, Hex("48 89 5C 24 08 48 89 6C 24 10 48 89 74 24 18 57")),
        };

        // vtable slots: (name, slot address RVA, expected function RVA)
        private static readonly (string name, long slotRva, long expectRva)[] BoxSlots =
        {
            ("receive closure vtable slot 2 (receive-all confirm)", RvaReceiveCallableVt + 0x10, RvaReceiveAll),
            ("receive list lambda vtable slot 2", RvaListLambdaVt + 0x10, RvaListLambda),
            ("uGUIMaka vtable slot 81 (update)", RvaMakaVtable + 0x288, RvaMakaUpdate),
            ("uGUIMaka vtable slot 59 (current animation getter)", RvaMakaVtable + 0x1D8, RvaAnimGetter),
            ("uGUIRewardsList vtable slot 4 (GetDTI)", RvaRewardsListVt + 0x20, RvaRewardsListGetDti),
        };

        // rel32 targets: (name, instruction RVA, opcode bytes before the rel32, expected target RVA)
        private static readonly (string name, long at, byte[] op, long target)[] BoxXrefs =
        {
            ("box decide calls the is-empty test", 0x10FE8AC, new byte[] { 0xE8 }, RvaIsEmpty),
            ("box decide calls the box finish", 0x10FE8B8, new byte[] { 0xE8 }, RvaBoxFinish),
            ("box decide calls the receive list open", 0x10FE9C9, new byte[] { 0xE8 }, RvaListOpen),
            ("receive-all confirm calls give the results", 0x10FABDB, new byte[] { 0xE8 }, RvaGiveResults),
            ("give the results calls give item", 0x1106DBC, new byte[] { 0xE8 }, RvaGiveItem),
            ("the menu init registers the box decide", 0x1103936, new byte[] { 0x48, 0x8D, 0x15 }, RvaBoxDecide),
            ("the receive list lambda builds the receive closure", 0x10FB0A7, new byte[] { 0x48, 0x8D, 0x05 }, RvaReceiveCallableVt),
        };

        // ---------- state of the box part ----------
        private bool _boxOk;                       // all box load checks passed and the hook is on
        private volatile bool _boxCodeChanged;     // a called box function changed after loading: box part off for the session
        private long _actedFrame = -1;             // frame of the last game call made by this plugin (one per frame)
        private int _passedPresses;                // Decide presses passed to the game (written by the hook, maybe on another thread)
        private int _boxOffChat;                   // the "box part is off" chat line was queued (0/1)
        private Arm _arm;                          // the meld whose box is watched (only touched in OnUpdate)

        private delegate* unmanaged<nint, nint, nint, void> _fnReceiveAll;
        private delegate* unmanaged<nint, uint, ulong, void> _fnBoxDecide;
        private delegate* unmanaged<int, int, ulong> _fnBoxRoom;
        private delegate* unmanaged<int, int> _fnBoxCategory;

        // first 16 bytes of the called functions at load, compared again right before each call
        private const int HeadDecide = 0, HeadReceive = 1, HeadRoom = 2, HeadCategory = 3;
        private static readonly (string name, long rva)[] HeadFuncs =
        {
            ("box decide", RvaBoxDecide), ("receive-all confirm", RvaReceiveAll), ("box room", RvaBoxRoom), ("box category", RvaBoxCategory),
        };
        private readonly byte[][] _boxHeads = new byte[4][];

        private int BoxFramesNow() => Math.Clamp(_config?.BoxStableFrames ?? 12, 1, 600);
        private int BoxMsNow() => Math.Clamp(_config?.BoxStableMs ?? 200, 0, 10000);

        internal enum BoxStage { Set, Saving, Drawing, Box }
        internal enum BoxSub { Unknown, S1, S2, S3, S4 }
        internal enum BoxAct { None, Receive, Appraise, Finish, TakeOver }
        private enum LeftWhy { Fit, Hold, Other }

        internal struct Entry
        {
            public int Index;
            public uint Id;
            public int Count;
        }

        private sealed class Arm
        {
            public long Gui; public int Row, Ticket, N, Passed;
            public bool Dry, SkipAppraisal;
            public BoxStage Stage = BoxStage.Set;
            public long SetMs, SetFrame, StageMs, StageFrame;
            public int DropVotes;
            public bool Opened, Checked, HandsOff, Stopped, Received, Appraised, FinishCalled, Chatted, IdleNoted;
            public string HandsOffWhy;
            public long OpenMs, OpenFrame, ReceiveMs = -1, AppraiseMs = -1, FinishMs = -1, IdleSinceMs;
            public readonly int[] Ids = new int[40];
            public int Given;
            public byte[] Key; public long KeyFrame, KeyMs;
            public int AnimOk, AnimState = -1; public long AnimOkMs; public string AnimInfo;
            public string LastWait, LastState;
            public int Actions;
        }

        // ---------- safe memory reading (pointer typed) ----------
        [DllImport("kernel32.dll", EntryPoint = "ReadProcessMemory", SetLastError = false)]
        private static extern bool ReadProcessMemoryP(IntPtr process, IntPtr address, void* buffer, nint size, out nint done);

        private static bool Plausible(long p) => p >= 0x10000 && p < 0x7FFF_FFFF_0000;

        private static bool R<T>(long address, out T value) where T : unmanaged
        {
            value = default;
            if (!Plausible(address)) return false;
            T v;
            try
            {
                if (!ReadProcessMemoryP(Self, new IntPtr(address), &v, sizeof(T), out var n) || n != sizeof(T)) return false;
            }
            catch { return false; }
            value = v;
            return true;
        }

        private static long P(long address) => R(address, out long v) ? v : 0;

        // ---------- load ----------
        private bool BoxLoadChecks(List<string> checks, out string firstFailure)
        {
            bool ok = true;
            string first = null;
            void Add(bool same, string what)
            {
                checks.Add(what);
                if (!same) { ok = false; first ??= what; }
            }
            foreach (var c in BoxCode)
            {
                bool same = c.Matches(_exe, out var found);
                Add(same, $"{c.Name} exe+0x{c.Rva:X} {(same ? "ok" : "DIFFERENT: " + found)}");
            }
            foreach (var (name, slot, expect) in BoxSlots)
            {
                long v = ReadPtr(_exe + slot);
                bool same = v == _exe + expect;
                Add(same, $"{name} {(same ? "ok" : $"DIFFERENT: 0x{v:X}")}");
            }
            foreach (var (name, at, op, target) in BoxXrefs)
            {
                var got = new byte[op.Length];
                bool isOp = TryRead(_exe + at, got) && got.AsSpan().SequenceEqual(op);
                long t = isOp ? Rel32Target(_exe + at, op.Length) : 0;
                bool same = isOp && t == _exe + target;
                Add(same, $"{name} (exe+0x{at:X}) {(same ? "ok" : isOp ? $"DIFFERENT: target 0x{t:X}" : "DIFFERENT: not the expected instruction " + BitConverter.ToString(got))}");
            }
            firstFailure = first;
            return ok;
        }

        private void BoxSetCalls()
        {
            for (int i = 0; i < HeadFuncs.Length; i++)
            {
                var b = new byte[16];
                if (!TryRead(_exe + HeadFuncs[i].rva, b)) { _boxOk = false; Write($"box: OFF (the start of {HeadFuncs[i].name} cannot be read)"); return; }
                _boxHeads[i] = b;
            }
            _fnReceiveAll = (delegate* unmanaged<nint, nint, nint, void>)(_exe + RvaReceiveAll);
            _fnBoxDecide = (delegate* unmanaged<nint, uint, ulong, void>)(_exe + RvaBoxDecide);
            _fnBoxRoom = (delegate* unmanaged<int, int, ulong>)(_exe + RvaBoxRoom);
            _fnBoxCategory = (delegate* unmanaged<int, int>)(_exe + RvaBoxCategory);
        }

        // null = the first 16 bytes of these functions are still the ones read at load; otherwise what changed
        private string BoxHeadChanged(int[] which)
        {
            foreach (int i in which)
            {
                if (_boxHeads[i] == null) return $"the start of {HeadFuncs[i].name} was not read at load";
                if (!BytesAre(_exe + HeadFuncs[i].rva, _boxHeads[i], out var now))
                    return $"the start bytes of {HeadFuncs[i].name} are now {BitConverter.ToString(now)}";
            }
            return null;
        }

        // one chat line per session when the box part is off for a code reason
        private void BoxOffChat(bool changedLater)
        {
            if (System.Threading.Interlocked.Exchange(ref _boxOffChat, 1) != 0) return;
            if (_config == null || !_config.ChatMessage) return;
            Chat(changedLater
                ? L("MeldTicket40: the appraisal box is no longer gone through automatically until the game is restarted (for safety). The box works as usual.",
                    "【錬金】鑑定BOX の自動は、安全のため、この起動のあいだ止めました。鑑定BOX はいつもどおり手で進められます")
                : L("MeldTicket40: the appraisal box is not gone through automatically in this game session (a start check failed; see the SharpPluginLoader log).",
                    "【錬金】鑑定BOX の自動は、この起動では切れています（起動したときの確かめが合わなかったため）"));
        }

        // ---------- arming: right after the plugin's own SetTicketCount ----------
        private void BoxArm(long gui, int row, int ticket, int n, bool good)
        {
            if (_arm != null) EndArm("BOX DROPPED: a new meld was set; the box of the earlier meld is left to the player");
            if (_config == null || !_config.BoxAuto) { Write("    box: not armed (BoxAuto is off)"); return; }
            if (!_boxOk || _boxCodeChanged)
            {
                Write("    box: not armed (the appraisal box automation is off for this session: " +
                      (_boxCodeChanged ? "the game code it calls changed after loading)" : "a load check failed, see the load line)"));
                BoxOffChat(_boxCodeChanged);
                return;
            }
            if (!good) { Write("    box: not armed (the row count or [28F4] was not as expected right after SetTicketCount)"); return; }
            long now = Ms;
            var a = new Arm
            {
                Gui = gui, Row = row, Ticket = ticket, N = n, Passed = System.Threading.Volatile.Read(ref _passedPresses),
                Dry = _config.BoxDryRun, SkipAppraisal = _config.BoxSkipAppraisal,
                SetMs = now, SetFrame = _frame, StageMs = now, StageFrame = _frame,
            };
            _arm = a;
            if (a.Dry) OpenLog();
            Write($"BOX ARMED for the meld of {n} (gui 0x{gui:X}, row {row}, ticket {ticket})" +
                  (a.Dry ? " - BoxDryRun: nothing will be called, the player goes through the box" : "") +
                  $"; BoxSkipAppraisal={a.SkipAppraisal}, BoxStableFrames={BoxFramesNow()}, BoxStableMs={BoxMsNow()}");
        }

        private void EndArm(string line)
        {
            Write(line);
            _arm = null;
        }

        // ---------- every frame ----------
        private void BoxTick(long gap)
        {
            var a = _arm;
            if (a == null) return;
            if (gap > GapMs)
            {
                EndArm($"BOX DROPPED: OnUpdate was not called for {gap} ms (events muted by a menu mod, or the game stalled); what happened meanwhile is not known, so the box is left to the player");
                return;
            }
            if (!_ready || _config == null || !_config.Enabled) { EndArm("BOX DROPPED: Enabled is off; the box is left to the player"); return; }
            if (!_config.BoxAuto) { EndArm("BOX DROPPED: BoxAuto was switched off; the box is left to the player"); return; }
            if (_threadBlocked || _codeChanged || _boxCodeChanged || !_boxOk)
            {
                EndArm("BOX DROPPED: the plugin stopped for safety (thread or game code changed); the box is left to the player");
                return;
            }
            if (System.Threading.Volatile.Read(ref _passedPresses) != a.Passed)
            {
                EndArm("BOX DROPPED: a Decide went to the game (normal number selector); that meld is the game's own");
                return;
            }

            var s = BoxRead(a.Gui, a.Row);
            var gone = Gone(s);
            if (gone != null) { EndArm($"BOX DROPPED: {gone}"); return; }
            if (s.M.Mode != 4 || s.M.ModeCopy != 4)
            {
                EndArm($"BOX DROPPED: mode [28F0] = {s.M.Mode}, [28F4] = {s.M.ModeCopy}: not the ticket meld any more (the list was closed?)");
                return;
            }

            if (a.Stage != BoxStage.Box)
            {
                if (!a.HandsOff && HoldKeyDown()) LeaveBox(a, $"{_holdName} was held during the meld (stage {a.Stage})", LeftWhy.Hold);
                bool active = BoxActive(s);
                var next = StageStep(a.Stage, Ms - a.StageMs, s.RowCount, s.B(0x2922), s.B(0x2910), active, out var drop);
                if (drop != null)
                {
                    // three frames in a row, so that a read in the middle of the game's own update does not end the watch
                    if (++a.DropVotes >= 3) EndArm($"BOX DROPPED in stage {a.Stage}: {drop}");
                    return;
                }
                a.DropVotes = 0;
                if (next != a.Stage)
                {
                    Write($"BOX {a.Stage} -> {next} +{Ms - a.SetMs} ms, {_frame - a.SetFrame} frames after the set " +
                          $"([2922]={s.B(0x2922)} [2910]={s.B(0x2910)} row {a.Row} count {s.RowCount} [A678]={s.M.Draws} [8954]={s.Count})");
                    a.Stage = next;
                    a.StageMs = Ms;
                    a.StageFrame = _frame;
                }
                if (a.Stage != BoxStage.Box) return;
            }
            BoxFrame(a, s);
        }

        private void BoxFrame(Arm a, BoxSnap s)
        {
            if (!BoxActive(s)) { BoxClosed(a); return; }
            if (!a.Opened)
            {
                OpenBox(a, s);
                if (_arm != a) return;
            }
            SampleBox(a, s);
            var sub = Classify(s);
            int busy = ListBusy(out var listInfo, out var listKey);
            LogBoxState(a, s, sub, busy, listKey);
            if (a.HandsOff || a.Stopped) return;
            if (a.FinishCalled && !a.Dry) { Stop(a, "the box is still open a frame after the finish call", false); return; }

            // the player takes over
            if (HoldKeyDown()) { LeaveBox(a, $"{_holdName} was held while the box was open", LeftWhy.Hold); return; }
            if (!a.Received && !SameIds(s, a.Ids))
            {
                LeaveBox(a, $"the results changed before the plugin's receive-all (a cell was received or the box was sold by hand): {IdsText(s)}", LeftWhy.Other);
                return;
            }
            if (busy == 1 && !(a.Dry && a.Received))
            {
                LeaveBox(a, $"the item list window is open ({listInfo}): \"receive all\" was pressed by hand", LeftWhy.Other);
                return;
            }

            var want = Choose(sub, a.SkipAppraisal, a.Received, a.Appraised, a.FinishCalled);
            if (want == BoxAct.TakeOver) { LeaveBox(a, "the box became empty without the plugin's receive-all", LeftWhy.Other); return; }
            var wait = BoxWait(a, s, sub, busy, listInfo, want, out var detail);
            if (wait == null)
            {
                // the step. Null: it ran (or the box was left to the player, stopped or dropped). Otherwise the check right
                // before the call did not hold; that counts as a wait, so it is logged once and the 5 s note still comes.
                var notDone = want == BoxAct.Receive ? DoReceive(a) : want == BoxAct.Appraise ? DoAppraise(a) : want == BoxAct.Finish ? DoFinish(a) : null;
                if (notDone == null) { a.LastWait = null; return; }
                wait = "not done, right before the call: " + notDone;
                detail = null;
            }
            if (wait != a.LastWait)
            {
                Write($"WAIT ({WantName(want)}) in {sub}: {wait}{(detail != null ? " [" + detail + "]" : "")}");
                a.LastWait = wait;
            }
            if (!a.IdleNoted && Ms - a.IdleSinceMs >= 5000)
            {
                a.IdleNoted = true;
                Write($"NOTE: nothing was done for {Ms - a.IdleSinceMs} ms in the box; still waiting ({WantName(want)}): {wait}{(detail != null ? " [" + detail + "]" : "")}");
            }
        }

        // ---------- the pure rules (no game reads) ----------
        // The stages before the box. Returns the next stage; "drop" says why the watch should end (null: go on).
        internal static BoxStage StageStep(BoxStage stage, long msInStage, int rowCount, byte b2922, byte b2910, bool boxActive, out string drop)
        {
            drop = null;
            switch (stage)
            {
                case BoxStage.Set:
                    if (b2910 != 0) return BoxStage.Drawing;
                    if (b2922 != 0) return BoxStage.Saving;
                    if (rowCount == 0) { drop = "the meld was not confirmed (the row count went back to 0 without a save: answered No, or cancelled)"; return stage; }
                    if (msInStage > 30000) { drop = "the meld was not confirmed within 30 s"; return stage; }
                    return stage;
                case BoxStage.Saving:
                    if (b2910 != 0) return BoxStage.Drawing;
                    if (b2922 == 0 && boxActive) return BoxStage.Box;
                    if (msInStage > 60000) { drop = "the save did not lead to the meld within 60 s"; return stage; }
                    return stage;
                case BoxStage.Drawing:
                    if (b2910 == 0) { if (boxActive) return BoxStage.Box; drop = "no box after the draws"; return stage; }
                    if (msInStage > 60000) { drop = "the meld animation and the draws did not end within 60 s"; return stage; }
                    return stage;
                default:
                    return stage;
            }
        }

        internal static BoxSub Classify(byte b2914, byte b2917, byte b2918, byte b2919, byte b2920, byte b2921, bool empty)
        {
            if (empty) return BoxSub.S4;
            if (b2914 != 0 || b2918 != 0 || b2919 != 0 || b2920 != 0 || b2921 != 0) return BoxSub.S2;
            if (b2917 == 1) return BoxSub.S1;
            if (b2917 == 0) return BoxSub.S3;
            return BoxSub.Unknown;
        }

        private static BoxSub Classify(BoxSnap s) =>
            Classify(s.B(0x2914), s.B(0x2917), s.B(0x2918), s.B(0x2919), s.B(0x2920), s.B(0x2921), s.Empty);

        // The one step wanted in a sub-state. Finish only after the plugin's own receive-all; receive only before it.
        internal static BoxAct Choose(BoxSub sub, bool skipAppraisal, bool received, bool appraised, bool finishCalled)
        {
            switch (sub)
            {
                case BoxSub.S1: return received ? BoxAct.None : skipAppraisal ? BoxAct.Receive : appraised ? BoxAct.None : BoxAct.Appraise;
                case BoxSub.S3: return received ? BoxAct.None : BoxAct.Receive;
                case BoxSub.S4: return !received ? BoxAct.TakeOver : finishCalled ? BoxAct.None : BoxAct.Finish;
                default: return BoxAct.None;
            }
        }

        private static string WantName(BoxAct w) =>
            w == BoxAct.Receive ? "receive-all" : w == BoxAct.Appraise ? "appraise" : w == BoxAct.Finish ? "finish" : "no step";

        // ---------- reading ----------
        private sealed class BoxSnap
        {
            public Snap M;                                   // the ticket part's read (vtable, alive, active list, mode, rows)
            public bool Ok;                                  // the box fields below were read
            public int Phase, Cursor;
            public uint F2298, F229C;
            public byte In1, In2, AnimPending;
            public readonly byte[] Flags = new byte[FlagBlockLen];   // +0x2910..+0x2923
            public readonly byte[] Results = new byte[IdsLen];       // +0x88B4 int[40], then +0x8954
            public long List, Grid, QueuedAnim;
            public bool ListOk, GridOk, CurOk;               // CurOk: the grid's input cursor GridCurB was read
            public byte ListLock, GridLockByte;
            public int Cells, Sec0End, Sec1End, GridCurA, GridCurB, Buttons;
            public int RowCount = -1;                        // count of the armed row (-1: not read)

            public byte B(int off) => Flags[off - OffFlagBlock];
            public float Timer => BitConverter.ToSingle(Flags, 0x291C - OffFlagBlock);
            public int Id(int i) => BitConverter.ToInt32(Results, i * 4);
            public int Count => BitConverter.ToInt32(Results, 0xA0);
            // the game's is-empty test for the ticket meld: mode 4 and all 40 results 0
            public bool Empty
            {
                get
                {
                    if (M == null || M.ModeCopy != 4) return false;
                    for (int i = 0; i < 40; i++) if (Id(i) != 0) return false;
                    return true;
                }
            }
        }

        private BoxSnap BoxRead(long gui, int row)
        {
            var m = Read(gui);
            if (m == null) return null;
            var s = new BoxSnap { M = m };
            s.Ok = R(gui + OffGuiPhase, out s.Phase) & R(gui + OffFlags2298, out s.F2298) & R(gui + OffInputFlags, out s.F229C)
                   & R(gui + OffInput1, out s.In1) & R(gui + OffInput2, out s.In2) & TryRead(gui + OffFlagBlock, s.Flags)
                   & TryRead(gui + OffIds, s.Results) & R(gui + OffAnimPending, out s.AnimPending);
            R(gui + OffBoxCursor, out s.Cursor);
            R(gui + OffQueuedAnim, out s.QueuedAnim);
            s.List = P(gui + OffTicketList);
            s.Grid = P(gui + OffBoxGrid);
            s.ListOk = Plausible(s.List) && R(s.List + GridLock, out s.ListLock);
            s.GridOk = Plausible(s.Grid) && R(s.Grid + GridLock, out s.GridLockByte) && R(s.Grid + GridCells, out s.Cells)
                       && R(s.Grid + GridSec0End, out s.Sec0End) && R(s.Grid + GridSec1End, out s.Sec1End);
            if (s.GridOk)
            {
                R(s.Grid + GridCursorA, out s.GridCurA);
                s.CurOk = R(s.Grid + GridCursorB, out s.GridCurB);
                R(s.Grid + GridButtons, out s.Buttons);
            }
            if (row >= 0 && row < 4) ReadInt(gui + (long)row * RowStride + OffRowCount, out s.RowCount);
            return s;
        }

        // null = the melding menu is still the one watched and can be read; otherwise why not
        private string Gone(BoxSnap s)
        {
            if (s == null || s.M == null) return "the melding menu cannot be read";
            var m = s.M;
            if (m.Vtable != _exe + RvaMakaVtable) return $"not the melding menu any more (vtable 0x{m.Vtable:X})";
            if ((m.Flags & 0xE) == 0) return $"the melding menu is not alive (flag byte 0x{m.Flags:X2})";
            if (!m.Active) return m.ActiveCount < 0 ? "the active GUI list cannot be read" : "the melding menu is not among the active GUI objects";
            if (!m.FirstMaka) return "another melding menu comes first in the active GUI list";
            if (!s.Ok) return "the box fields of the melding menu cannot be read";
            return null;
        }

        // the box is open and takes input: ticket meld, no meld pending, grid input open, ticket list locked
        private static bool BoxActive(BoxSnap s) =>
            s.M.Mode == 4 && s.M.ModeCopy == 4 && s.B(0x2910) == 0 && s.B(0x2922) == 0
            && s.GridOk && s.GridLockByte == 0 && s.ListOk && s.ListLock == 1;

        // the index passed to the box decide must lie in the button row: [grid+0x500] <= index < [grid+0x504]. An index at
        // or past every section end counts as an item cell, and the item branch would read results[index].
        private static bool IndexOk(BoxSnap s) =>
            s.GridOk && s.Sec0End == 40 && s.Sec1End > 40 && s.Sec1End <= s.Cells && s.Cells >= 41 && s.Cells <= 64;

        // The grid's input cursor (GridCursorB) is the index the game passes to the box decide when the player presses
        // Decide or clicks in the box. On a result cell that decide gives this one result to the item box; on the button
        // row it never touches the item box. The game's GUI input may run on another thread than OnUpdate, so receive-all
        // is called only while the cursor is on the button row: a press of the player at that moment cannot then give a
        // result at the same time as receive-all.
        internal static bool OnButtonRow(int cursor, int sec0End, int sec1End) => cursor >= sec0End && cursor < sec1End;

        private static bool CursorOnButtons(BoxSnap s) => s.GridOk && s.CurOk && OnButtonRow(s.GridCurB, s.Sec0End, s.Sec1End);

        private static string CursorText(BoxSnap s) =>
            $"cursor [grid+0x274] = {(s.GridOk && s.CurOk ? s.GridCurB.ToString() : "not read")}, button row {s.Sec0End}-{s.Sec1End - 1}";

        // From OnUpdate this is a focus test (+0x22C1 or +0x22C2 set: this GUI has the input focus; bit 10 of +0x229C
        // clear), not an input lock. The animation is checked separately (AnimDone).
        private static bool HasFocus(BoxSnap s) => ((s.F229C >> 10) & 1) == 0 && (s.In1 != 0 || s.In2 != 0);

        private static bool SameIds(BoxSnap s, int[] ids)
        {
            for (int i = 0; i < 40; i++) if (s.Id(i) != ids[i]) return false;
            return true;
        }

        private static int NonZero(BoxSnap s)
        {
            int n = 0;
            for (int i = 0; i < 40; i++) if (s.Id(i) != 0) n++;
            return n;
        }

        private static List<Entry> Entries(BoxSnap s)
        {
            var e = new List<Entry>();
            for (int i = 0; i < 40; i++)
            {
                int id = s.Id(i);
                if (id != 0) e.Add(new Entry { Index = i, Id = unchecked((uint)id), Count = 1 });
            }
            return e;
        }

        private static string IdsText(BoxSnap s)
        {
            var sb = new StringBuilder();
            int zero = 0;
            for (int i = 0; i < 40; i++)
            {
                int id = s.Id(i);
                if (id == 0) { zero++; continue; }
                if (sb.Length > 0) sb.Append(", ");
                sb.Append($"#{i} {id}");
            }
            return (sb.Length > 0 ? sb.ToString() : "(none)") + $"; {zero} of 40 are 0; [8954] = {s.Count}";
        }

        private static string EntriesText(List<Entry> e) =>
            e.Count == 0 ? "(empty)" : string.Join(", ", e.Select(x => $"#{x.Index} id {x.Id}"));

        private string BoxText(BoxSnap s) =>
            $"results {NonZero(s)} ([8954] {s.Count}); grid 0x{s.Grid:X} cells {s.Cells} section ends [500]={s.Sec0End} [504]={s.Sec1End} " +
            $"buttons shown {s.Buttons} cursors {s.GridCurA}/{s.GridCurB} lock {s.GridLockByte}; ticket list 0x{s.List:X} lock {s.ListLock}; " +
            $"box cursor [290C]={s.Cursor}; flags 2910-2923 {Convert.ToHexString(s.Flags)} (timer {s.Timer:0.###}); " +
            $"A200={s.AnimPending} queued 0x{s.QueuedAnim:X}; phase {s.Phase} focus {(HasFocus(s) ? "yes" : "no")} " +
            $"(22C1={s.In1} 22C2={s.In2} 229C=0x{s.F229C:X} 2298=0x{s.F2298:X})";

        // the state compared for "unchanged": the flag bytes, the results and their count, the pending animation, both locks,
        // and the grid's input cursor (so a step waits until the player has stopped moving the cursor in the box)
        private static byte[] BoxKey(BoxSnap s)
        {
            var k = new byte[FlagBlockLen + IdsLen + 3 + 4];
            s.Flags.CopyTo(k, 0);
            s.Results.CopyTo(k, FlagBlockLen);
            k[FlagBlockLen + IdsLen] = s.AnimPending;
            k[FlagBlockLen + IdsLen + 1] = s.GridLockByte;
            k[FlagBlockLen + IdsLen + 2] = s.ListLock;
            BitConverter.GetBytes(s.CurOk ? s.GridCurB : int.MinValue).CopyTo(k, FlagBlockLen + IdsLen + 3);
            return k;
        }

        private void SampleBox(Arm a, BoxSnap s)
        {
            int anim = AnimDone(a.Gui, out a.AnimInfo);
            a.AnimState = anim;
            if (anim == 1) { if (a.AnimOk++ == 0) a.AnimOkMs = Ms; }
            else a.AnimOk = 0;
            var key = BoxKey(s);
            if (a.Key == null || !key.AsSpan().SequenceEqual(a.Key)) { a.Key = key; a.KeyFrame = _frame; a.KeyMs = Ms; }
        }

        private bool AnimSettled(Arm a) => a.AnimOk >= BoxFramesNow() && Ms - a.AnimOkMs >= BoxMsNow();
        private bool KeyStable(Arm a) => _frame - a.KeyFrame >= BoxFramesNow() && Ms - a.KeyMs >= BoxMsNow();

        // Why nothing is done in this frame (null: the step may run now). The texts stay the same while the reason lasts,
        // so the log gets one line per change.
        private string BoxWait(Arm a, BoxSnap s, BoxSub sub, int busy, string listInfo, BoxAct want, out string detail)
        {
            detail = null;
            if (s.AnimPending != 0) return "a queued box animation is still pending ([A200] = 1)";
            if (s.B(0x2911) != 0 || s.B(0x2912) != 0 || s.B(0x2913) != 0)
                return $"a menu step is still pending in the game's update ([2911]={s.B(0x2911)} [2912]={s.B(0x2912)} [2913]={s.B(0x2913)})";
            if (s.Phase != 2) return $"the melding menu is not open (phase {s.Phase})";
            if (!HasFocus(s)) return $"the melding menu does not have the input focus (22C1={s.In1} 22C2={s.In2} 229C=0x{s.F229C:X})";
            if (busy == 1) return $"the item list window is open, opening or closing ({listInfo})";
            if (busy != 0) return $"the item list window cannot be checked ({listInfo})";
            var q = QueueBlock(out detail);
            if (q != null) return q;
            if (!AnimSettled(a))
            {
                detail = a.AnimInfo;
                return a.AnimOk > 0 ? "the box animation has just finished, waiting BoxStableFrames / BoxStableMs"
                     : a.AnimState < 0 ? "the box animation cannot be read; the game's animation finished test is not known to be true"
                     : "the box animation is still playing (the game's animation finished test is false)";
            }
            if (!KeyStable(a)) return "the box changed less than BoxStableFrames frames / BoxStableMs ms ago";
            if (want == BoxAct.Receive && !CursorOnButtons(s))
            {
                detail = CursorText(s);
                return "the box cursor is not on the button row (a result cell, or it cannot be read); receive-all waits until it is";
            }
            if ((want == BoxAct.Finish || want == BoxAct.Appraise) && !IndexOk(s))
            {
                detail = $"[grid+0x500] = {s.Sec0End}, [grid+0x504] = {s.Sec1End}, cells [grid+0x1D8] = {s.Cells}";
                return "the box grid is no longer as it was when the box opened; the box button function is not called";
            }
            if (_actedFrame == _frame) return "a game function was already called in this frame";
            if (want == BoxAct.None)
            {
                if (sub == BoxSub.S2) return "the game is appraising (S2)";
                if (sub == BoxSub.Unknown) return $"the box state is not known (flags 2910-2923 {Convert.ToHexString(s.Flags, 0, 12)}..)";
                if (a.Dry) return $"dry run: waiting for the player ({sub})";
                if (sub == BoxSub.S1 && a.Appraised) return "the appraisal was started, waiting for the game (S1)";
                return $"nothing to do in {sub}";
            }
            return null;
        }

        // The game's "current GUI animation finished" test (RvaAnimDoneTest, with gui and 0) done with own reads; its code
        // and the getter's are checked at load. 1 finished, 0 still playing, -1 cannot be read (treated as not finished).
        private static int AnimDone(long gui, out string info)
        {
            info = null;
            if (!R(gui + 0x370, out byte f370)) return -1;
            if ((f370 & 1) == 0) { info = "no animation control (+0x370 bit 0 clear)"; return 1; }
            if (!R(gui + 0x2E0, out long a)) return -1;
            if (a == 0) { info = "no current animation (+0x2E0 = 0)"; return 1; }
            if (!R(a + 4, out int playState)) return -1;
            if (playState != 2) { info = $"current animation state {playState} (not 2)"; return 1; }
            if (!R(a + 0x18, out uint idx) || !R(gui + 0x2D4, out float cur) || !R(gui + 0x2B0, out long table)) return -1;
            if (!R(table + idx * 24L + 0x10, out long e) || !R(e + 4, out uint len)) return -1;
            bool playing = (float)len > cur || (len == 0 && (cur == 0f || float.IsNaN(cur)));
            info = $"animation {idx} frame {cur:0.##} of {len}";
            return playing ? 0 : 1;
        }

        // Queued or open GUI requests that a call must not run past. Null when none.
        private string QueueBlock(out string detail)
        {
            detail = null;
            long g = P(_exe + RvaMhGuiPtr);
            if (!Plausible(g) || !R(g + GuiReqCount, out long q) || !R(g + GuiMsgReqCount, out long qm) || !R(g + GuiMsgBusy, out byte msg))
                return "the GUI request queues (sMhGUI+0xBD68 / +0x8F60 / +0x146C0) cannot be read";
            if (q != 0) return $"{q} GUI request(s) pending (sMhGUI+0xBD68)";
            if (qm != 0) return $"{qm} Yes/No or message request(s) queued (sMhGUI+0x8F60)";
            if (msg != 0)
            {
                detail = MsgWindowText(g);
                return "a message or Yes/No window is queued or open (sMhGUI+0x146C0)";
            }
            return null;
        }

        private static string MsgWindowText(long g)
        {
            long w = P(g + GuiMsgWindow);
            if (!Plausible(w)) return "message window sMhGUI+0x13D60 not found";
            string f = R(w + 0x2298, out uint fl) ? $"0x{fl:X}" : "?";
            string c = R(w + 0x2C38, out long n) ? n.ToString() : "?";
            return $"message window 0x{w:X}: +0x2298 = {f}, queued messages (+0x2C38) = {c}";
        }

        private string QueueText()
        {
            long g = P(_exe + RvaMhGuiPtr);
            string q = R(g + GuiReqCount, out long qn) ? qn.ToString() : "?";
            string qm = R(g + GuiMsgReqCount, out long qmn) ? qmn.ToString() : "?";
            string m = R(g + GuiMsgBusy, out byte mb) ? mb.ToString() : "?";
            return $"GUI requests {q} Yes/No requests {qm} message window busy {m}";
        }

        // ---------- the item list window (uGUIRewardsList) ----------
        // Every GUI has a phase at +0x1D04 (0 closed, 1 opening, 2 open, 3 closing); a pending open request is bit 0x10 of
        // +0x2298. 1 busy, 0 closed, -1 not found or cannot be read.
        private long _listUnit;
        private long _listScanFrame = -1000;

        private int ListBusy(out string info, out string key)
        {
            if (_listUnit != 0 && P(_listUnit) != _exe + RvaRewardsListVt) _listUnit = 0;
            if (_listUnit == 0 && _frame - _listScanFrame >= 60)
            {
                _listScanFrame = _frame;
                _listUnit = FindListUnit();
            }
            if (_listUnit == 0) { info = key = "uGUIRewardsList not found in sMhGUI+0x278"; return -1; }
            if (!R(_listUnit + OffGuiPhase, out int ph) || !R(_listUnit + OffFlags2298, out uint fl))
            {
                info = key = $"uGUIRewardsList 0x{_listUnit:X} cannot be read";
                return -1;
            }
            info = $"uGUIRewardsList 0x{_listUnit:X} phase {ph} flags 0x{fl:X}";
            key = $"0x{_listUnit:X}:{ph}:{(fl & 0x10) != 0}";
            if (ph < 0 || ph > 3) return -1;
            return ph != 0 || (fl & 0x10) != 0 ? 1 : 0;
        }

        private long FindListUnit()
        {
            long g = P(_exe + RvaMhGuiPtr);
            if (!Plausible(g) || !R(g + 0x268, out uint n) || n == 0 || n > 4096) return 0;
            long arr = P(g + 0x278);
            if (!Plausible(arr)) return 0;
            var buf = new byte[n * 8];
            if (!TryRead(arr, buf)) return 0;
            for (int i = 0; i < n; i++)
            {
                long u = BitConverter.ToInt64(buf, i * 8);
                if (Plausible(u) && P(u) == _exe + RvaRewardsListVt) return u;
            }
            return 0;
        }

        // ---------- the box opens ----------
        private void OpenBox(Arm a, BoxSnap s)
        {
            a.Opened = true;
            a.OpenMs = Ms;
            a.OpenFrame = _frame;
            a.IdleSinceMs = a.OpenMs;
            for (int i = 0; i < 40; i++) a.Ids[i] = s.Id(i);
            ListBusy(out var listInfo, out _);
            AnimDone(a.Gui, out var anim);
            Write($"BOX OPEN +{a.OpenMs - a.SetMs} ms ({_frame - a.SetFrame} frames) after the set: {BoxText(s)} | animation: {anim ?? "(cannot be read)"} | " +
                  $"list window: {listInfo} | {QueueText()}");
            Write($"    results: {IdsText(s)}");
            if (a.HandsOff) return;
            int nz = NonZero(s);
            string bad = null;
            if (a.N < 1 || a.N > 40 || s.Count != a.N || nz != a.N)
                bad = $"the box holds {nz} results ([8954] = {s.Count}), but the meld was set to {a.N}";
            else if (!IndexOk(s))
                bad = $"the box grid is not as expected ([grid+0x500] = {s.Sec0End}, want 40; [grid+0x504] = {s.Sec1End}, want more than 40 " +
                      $"and at most the cells; cells [grid+0x1D8] = {s.Cells}, want 41-64)";
            if (bad != null) { LeaveBox(a, bad, LeftWhy.Other); return; }
            if (!CallAllowed(a, HeadRoom, HeadCategory)) return;
            if (!BoxCheck(Entries(s), out var report, out _))
            {
                LeaveBox(a, $"not everything fits into the item box: {report}", LeftWhy.Fit);
                return;
            }
            a.Checked = true;
            Write($"    layout ok ({nz} results, buttons from index {s.Sec0End}); box check passed: {report}");
        }

        private void LogBoxState(Arm a, BoxSnap s, BoxSub sub, int busy, string listKey)
        {
            if (_w == null) return;
            // the appraisal timer (+0x291C) is left out: it changes on every frame of the appraisal
            var line = $"{sub}: results {NonZero(s)} ([8954] {s.Count}), flags 2910-291B {Convert.ToHexString(s.Flags, 0, 12)} " +
                       $"2920-2923 {Convert.ToHexString(s.Flags, 0x10, 4)}, A200 {s.AnimPending}, locks grid {s.GridLockByte} list {s.ListLock}, " +
                       $"cursors [290C] {s.Cursor} grid {s.GridCurA}/{s.GridCurB}, buttons {s.Buttons}, phase {s.Phase}, focus {(HasFocus(s) ? "yes" : "no")}, " +
                       $"animation finished {(a.AnimState == 1 ? "yes" : a.AnimState == 0 ? "no" : "unknown")}, " +
                       $"list window {(busy == 1 ? "busy" : busy == 0 ? "closed" : "unknown")} ({listKey}), {QueueText()}";
            if (line == a.LastState) return;
            a.LastState = line;
            Write($"BOX STATE +{Ms - a.OpenMs} ms {line}");
        }

        // ---------- right before each call ----------
        // the thread, the start bytes of the functions about to be called, and the hold key
        private bool CallAllowed(Arm a, params int[] heads)
        {
            uint tid = GetCurrentThreadId();
            if (_firstUpdateTid != 0 && tid != _firstUpdateTid)
            {
                _threadBlocked = true;
                StopChat();
                EndArm($"BOX DROPPED: this update runs on thread {tid}, OnUpdate ran on thread {_firstUpdateTid} at the start; the takeover is off for " +
                       "this session and the box is left to the player");
                return false;
            }
            var changed = BoxHeadChanged(heads);
            if (changed != null)
            {
                _boxCodeChanged = true;
                try { Log.Warn($"[MeldTicket40] {changed} (another mod hooked it after loading?); the appraisal box automation is off for this session"); } catch { }
                BoxOffChat(true);
                EndArm($"BOX DROPPED: {changed} (another mod hooked it after loading?); the appraisal box automation is off for this session and the box is left to the player");
                return false;
            }
            if (HoldKeyDown()) { LeaveBox(a, $"{_holdName} was held right before a call", LeftWhy.Hold); return false; }
            return true;
        }

        // ---------- the steps ----------
        // Each returns null when the step ran, or when the box was left to the player, stopped or dropped; otherwise why the
        // check right before the call did not hold (nothing was called; BoxFrame logs it as a wait).
        private string DoReceive(Arm a)
        {
            if (!CallAllowed(a, HeadReceive, HeadRoom, HeadCategory)) return null;
            var s = BoxRead(a.Gui, a.Row);           // read again right before the call
            string bad = Gone(s) ?? (BoxActive(s) ? null : "the box is no longer open");
            var sub = bad == null ? Classify(s) : BoxSub.Unknown;
            if (bad == null && sub != BoxSub.S1 && sub != BoxSub.S3) bad = $"the box is now in {sub}";
            if (bad == null && !SameIds(s, a.Ids)) bad = "the results changed";
            if (bad == null && !CursorOnButtons(s)) bad = $"the box cursor is not on the button row ({CursorText(s)})";
            if (bad == null && a.Received) bad = "receive-all was already done";
            if (bad != null) return bad;
            var entries = Entries(s);
            if (!BoxCheck(entries, out var report, out var cats))
            {
                LeaveBox(a, $"not everything fits into the item box (right before receive-all): {report}", LeftWhy.Fit);
                return null;
            }
            var ids = entries.Select(e => e.Id).Distinct().ToList();
            var before = BoxCounts(ids, cats);
            string what = $"receive-all exe+0x{RvaReceiveAll:X} in {sub} (+{Ms - a.OpenMs} ms after the box opened; {CursorText(s)}): " +
                          $"{entries.Count} entries: {EntriesText(entries)}";
            a.ReceiveMs = Ms;
            a.IdleSinceMs = a.ReceiveMs;
            a.IdleNoted = false;
            if (a.Dry)
            {
                a.Received = true;
                a.Given = entries.Count;
                Write($"WOULD {what}\n    box check passed: {report}");
                return null;
            }
            Write($"ACTION {what}\n    box check passed: {report}");

            // the same closure the game's receive list keeps for its Yes (vtable RvaReceiveCallableVt, +8 = the menu)
            nint clo = Marshal.AllocHGlobal(0x40);
            try
            {
                new Span<byte>((void*)clo, 0x40).Clear();
                *(long*)(clo + 0x00) = _exe + RvaReceiveCallableVt;
                *(long*)(clo + 0x08) = a.Gui;
                uint* u = stackalloc uint[2];
                int* answer = stackalloc int[2];
                u[0] = 0; u[1] = 0; answer[0] = 0; answer[1] = 0;   // 0 = Yes
                a.Received = true;
                a.Actions++;
                _actedFrame = _frame;
                _fnReceiveAll(clo, (nint)u, (nint)answer);
            }
            finally { Marshal.FreeHGlobal(clo); }

            var after = BoxRead(a.Gui, a.Row);
            int left = after != null && after.Ok ? NonZero(after) : -1;
            var counts = BoxCounts(ids, cats);
            var moved = new StringBuilder();
            foreach (var id in ids)
            {
                long sent = entries.Count(e => e.Id == id);
                bool hb = before.TryGetValue(id, out var b), ha = counts.TryGetValue(id, out var c);
                string d = hb && ha
                    ? $"{b.have} -> {c.have} ({(c.have - b.have == sent ? "+" + sent + ", all arrived" : $"{c.have - b.have:+#;-#;0}, the box had {sent}: not all in the item box")})"
                    : "item box not readable";
                moved.Append($" id {id}: {d};");
            }
            Write($"    after receive-all: entries left {(left < 0 ? "(could not read)" : left.ToString())}" +
                  (after != null && after.Ok ? $"; {IdsText(after)}; flags 2910-2923 {Convert.ToHexString(after.Flags)}" : ""));
            Write($"    item box:{moved}");
            a.Given = entries.Count - Math.Max(0, left);
            if (left != 0)
                Stop(a, left < 0 ? "the results cannot be read after receive-all"
                                 : $"{left} results are still in the box after receive-all; they stay in the box (the game shows its own notice; " +
                                   "the plugin never sells them, and the box closes only when it is empty)", left > 0);
            return null;
        }

        private string DoFinish(Arm a)
        {
            if (!CallAllowed(a, HeadDecide)) return null;
            var s = BoxRead(a.Gui, a.Row);
            string bad = Gone(s) ?? (!BoxActive(s) ? "the box is no longer open" : !s.Empty ? "the box is not empty"
                       : !IndexOk(s) ? "the box grid changed" : !a.Received ? "receive-all was not done" : a.FinishCalled ? "finish was already called" : null);
            if (bad != null) return bad;
            int index = s.Sec0End;   // the first button; on an empty box the decide takes the finish branch first
            string what = $"finish exe+0x{RvaBoxDecide:X}(gui, {index}, 0) on the empty box (+{Ms - a.ReceiveMs} ms after receive-all; {CursorText(s)})";
            a.FinishCalled = true;
            a.FinishMs = Ms;
            a.IdleSinceMs = a.FinishMs;
            a.IdleNoted = false;
            if (a.Dry) { Write("WOULD " + what); return null; }
            Write("ACTION " + what);
            a.Actions++;
            _actedFrame = _frame;
            _fnBoxDecide((nint)a.Gui, (uint)index, 0ul);
            var after = BoxRead(a.Gui, a.Row);
            bool closed = after != null && after.GridOk && after.GridLockByte == 1 && after.ListOk && after.ListLock == 0;
            Write($"    -> grid lock {(after != null && after.GridOk ? after.GridLockByte.ToString() : "?")}, ticket list lock " +
                  $"{(after != null && after.ListOk ? after.ListLock.ToString() : "?")}" +
                  (closed ? "" : " - NOTE: not as expected; the next frame decides (closed: done; still open: STOPPED)"));
            if (closed) Done(a);
            return null;
        }

        private string DoAppraise(Arm a)
        {
            if (!CallAllowed(a, HeadDecide)) return null;
            var s = BoxRead(a.Gui, a.Row);
            string bad = Gone(s) ?? (!BoxActive(s) ? "the box is no longer open" : null);
            if (bad == null && Classify(s) != BoxSub.S1) bad = $"the box is now in {Classify(s)}";
            if (bad == null && (s.B(0x2917) != 1 || s.B(0x2918) != 0 || s.B(0x2914) != 0 || s.B(0x2919) != 0)) bad = "the appraisal flags changed";
            if (bad == null && !SameIds(s, a.Ids)) bad = "the results changed";
            if (bad == null && !IndexOk(s)) bad = "the box grid changed";
            if (bad == null && !a.Checked) bad = "the box check at the opening did not pass";
            if (bad == null && (a.Appraised || a.Received)) bad = "the appraisal or receive-all was already done";
            if (bad != null) return bad;
            int index = s.Sec0End;   // the first button; not appraised yet: the decide takes the appraise branch
            string what = $"appraise exe+0x{RvaBoxDecide:X}(gui, {index}, 0) in S1 (+{Ms - a.OpenMs} ms after the box opened; {CursorText(s)})";
            a.Appraised = true;
            a.AppraiseMs = Ms;
            a.IdleSinceMs = a.AppraiseMs;
            a.IdleNoted = false;
            if (a.Dry) { Write("WOULD " + what); return null; }
            Write("ACTION " + what);
            a.Actions++;
            _actedFrame = _frame;
            _fnBoxDecide((nint)a.Gui, (uint)index, 0ul);
            var after = BoxRead(a.Gui, a.Row);
            bool started = after != null && after.Ok && after.B(0x2914) == 1 && after.B(0x2918) == 1;
            Write($"    -> [2914]={(after != null ? after.B(0x2914).ToString() : "?")} [2918]={(after != null ? after.B(0x2918).ToString() : "?")} " +
                  $"[2919]={(after != null ? after.B(0x2919).ToString() : "?")}" + (started ? " (the appraisal started)" : " - NOTE: not as expected"));
            return null;
        }

        // ---------- the end of a box ----------
        private void BoxClosed(Arm a)
        {
            if (a.Dry)
            {
                EndArm($"BOX ENDED (dry run): the box closed {Ms - a.OpenMs} ms after it opened ({Ms - a.SetMs} ms after the set); the player went through it" +
                       (a.HandsOff ? $"; a real run would have left it to the player ({a.HandsOffWhy})" : ""));
                return;
            }
            if (a.FinishCalled) { Done(a); return; }
            if (a.HandsOff) { EndArm($"BOX ENDED: the box closed {Ms - a.OpenMs} ms after it opened; it was left to the player ({a.HandsOffWhy})"); return; }
            if (a.Stopped) { EndArm($"BOX ENDED: the box closed {Ms - a.OpenMs} ms after it opened, after STOPPED"); return; }
            EndArm($"BOX DROPPED: the box closed without the plugin's finish ({Ms - a.OpenMs} ms after it opened; sold or finished by the player?)");
        }

        private void Done(Arm a)
        {
            Write($"BOX DONE: set -> open {a.OpenMs - a.SetMs} ms, open -> receive {a.ReceiveMs - a.OpenMs} ms, receive -> finish {a.FinishMs - a.ReceiveMs} ms, " +
                  $"total {a.FinishMs - a.SetMs} ms ({_frame - a.SetFrame} frames); actions {a.Actions}; {a.Given} results put into the item box" +
                  (a.AppraiseMs >= 0 ? $"; appraise -> receive {a.ReceiveMs - a.AppraiseMs} ms" : ""));
            BoxChat(a, string.Format(L("Melding results: {0} items put into the item box", "錬金の結果 {0} 個を倉庫に入れました"), a.Given));
            _arm = null;
        }

        // The box stays with the player for the rest of this meld: one own-log line, one SharpPluginLoader line, one chat line.
        private void LeaveBox(Arm a, string why, LeftWhy kind)
        {
            if (a.HandsOff) return;
            a.HandsOff = true;
            a.HandsOffWhy = why;
            Write($"BOX LEFT TO THE PLAYER{(a.Dry ? " (dry run)" : "")}: {why}");
            try { Log.Info($"[MeldTicket40] appraisal box left to the player{(a.Dry ? " (dry run)" : "")}: {why}"); } catch { }
            string key = string.IsNullOrWhiteSpace(_config?.HoldKeyForNormal) ? "the hold key" : _config.HoldKeyForNormal.Trim();
            BoxChat(a, kind == LeftWhy.Fit ? L("Appraisal box left to you: not everything fits in the item box", "鑑定BOX はそのままにしました（倉庫に入りきらないため）")
                     : kind == LeftWhy.Hold ? L($"Appraisal box left to you ({key} was held)", $"鑑定BOX はそのままにしました（{key} を押していたため）")
                     : L("Appraisal box left to you (for safety; see the log)", "鑑定BOX はそのままにしました（安全のため）"));
        }

        private void Stop(Arm a, string why, bool notAllFit)
        {
            if (a.Stopped) return;
            a.Stopped = true;
            Write($"STOPPED: {why}; nothing more is done on this box (it is left to the player)");
            try { Log.Warn($"[MeldTicket40] appraisal box STOPPED: {why}"); } catch { }
            BoxChat(a, notAllFit ? L("Appraisal box: some items did not fit and stay in the box", "鑑定BOX：倉庫に入りきらなかった分が残っています")
                                 : L("Appraisal box left to you (for safety; see the log)", "鑑定BOX はそのままにしました（安全のため）"));
        }

        // at most one chat line per box; none in a dry run
        private void BoxChat(Arm a, string text)
        {
            if (a.Chatted || a.Dry || _config == null || !_config.ChatMessage) return;
            a.Chatted = true;
            Chat(text);
        }

        // an error in BoxTick: the first stops the automation of the box, a second one ends the watch
        private void BoxError(Exception e)
        {
            var a = _arm;
            if (a == null) return;
            if (a.Stopped) EndArm($"BOX DROPPED after another error: {e.GetType().Name}: {e.Message}");
            else Stop(a, $"error: {e.GetType().Name}: {e.Message}", false);
        }

        // ---------- the item box check ----------
        private static bool BoxCat(int cat, out int baseOff, out int slots)
        {
            switch (cat)
            {
                case 0: baseOff = 0x38A08; slots = 200; return true;
                case 1: baseOff = 0x39688; slots = 200; return true;
                case 2: baseOff = 0x3A308; slots = 1250; return true;
                case 6: baseOff = 0x3F128; slots = 500; return true;
                default: baseOff = 0; slots = 0; return false;
            }
        }

        private long Ud()
        {
            long s = P(_exe + RvaUserData);
            if (!Plausible(s) || !R(s + 0xA0, out int idx) || idx < 0 || idx > 2) return 0;
            long b = P(s + 0xA8);
            return Plausible(b) ? b + idx * 0x26CC00L : 0;
        }

        private int GameBoxCategory(uint id) => _fnBoxCategory(unchecked((int)id));
        private uint GameBoxRoom(uint id) => unchecked((uint)_fnBoxRoom(unchecked((int)id), 1));

        // the slots of one item box category from the save data (16 bytes each: id at +8, count at +0xC); null = unreadable
        private byte[] ReadBoxCat(long ud, int cat)
        {
            if (!BoxCat(cat, out int baseOff, out int slots)) return null;
            var box = new byte[slots * 0x10];
            return TryRead(ud + baseOff, box) ? box : null;
        }

        private bool BoxCheck(List<Entry> entries, out string report, out Dictionary<uint, int> cats)
        {
            long ud = Ud();
            return FitCheck(entries, GameBoxCategory, GameBoxRoom, ud == 0 ? null : cat => ReadBoxCat(ud, cat), out report, out cats);
        }

        // The strict check: every entry fits into the item box. True only when it is proven. "category" and "room" are the
        // game's own functions, "box" reads the slots of one category (null: the save data cannot be read).
        internal static bool FitCheck(List<Entry> entries, Func<uint, int> category, Func<uint, uint> room, Func<int, byte[]> box,
                                      out string report, out Dictionary<uint, int> cats)
        {
            cats = new Dictionary<uint, int>();
            var sums = new Dictionary<uint, long>();
            foreach (var e in entries)
            {
                if (e.Id == 0 || e.Id == 0xFFFFFFFF || e.Count <= 0 || e.Count > 9999) { report = $"entry #{e.Index} has id {e.Id} count {e.Count}"; return false; }
                sums[e.Id] = (sums.TryGetValue(e.Id, out var v) ? v : 0) + e.Count;
            }
            if (box == null) { report = "the save data (sUserData) cannot be read"; return false; }
            var boxes = new Dictionary<int, byte[]>();
            var empty = new Dictionary<int, int>();
            var needNew = new Dictionary<int, int>();
            var sb = new StringBuilder();
            foreach (var (id, need) in sums)
            {
                int cat = category(id);
                cats[id] = cat;
                if (!BoxCat(cat, out _, out int slots)) { report = $"id {id}: category {cat} has no item box slots"; return false; }
                if (!boxes.TryGetValue(cat, out var b))
                {
                    b = box(cat);
                    if (b == null || b.Length < slots * 0x10) { report = $"the item box category {cat} cannot be read"; return false; }
                    boxes[cat] = b;
                    int n = 0;
                    for (int i = 0; i < slots; i++) if (BitConverter.ToUInt32(b, i * 0x10 + 8) == 0) n++;
                    empty[cat] = n;
                }
                int first = -1, existing = 0;
                for (int i = 0; i < slots; i++)
                {
                    if (BitConverter.ToUInt32(b, i * 0x10 + 8) != id) continue;
                    first = i;
                    existing = BitConverter.ToInt32(b, i * 0x10 + 0xC);
                    break;
                }
                uint gameRoom = room(id);
                if (first >= 0)
                {
                    long r = Math.Min(Math.Max(0L, 9999L - existing), gameRoom);
                    if (need > r) { report = $"id {id}: {need} to put in, room for {r} (box stack {existing}, game says {gameRoom})"; return false; }
                    sb.Append($" id {id}: {need} onto stack {existing} (room {r});");
                }
                else
                {
                    if (gameRoom != 9999 || need > 9999) { report = $"id {id}: {need} to put in, not in the box, game says room {gameRoom}"; return false; }
                    needNew[cat] = (needNew.TryGetValue(cat, out var k) ? k : 0) + 1;
                    sb.Append($" id {id}: {need} into a new slot (category {cat});");
                }
            }
            foreach (var (cat, n) in needNew)
            {
                if (n > empty[cat]) { report = $"category {cat}: {n} new kinds but only {empty[cat]} empty slots"; return false; }
                sb.Append($" category {cat}: {n} new kinds, {empty[cat]} empty slots;");
            }
            report = sb.ToString().Trim();
            return true;
        }

        // id -> (category, total count in the item box) for the given ids, read from the box itself
        private Dictionary<uint, (int cat, long have)> BoxCounts(IEnumerable<uint> ids, Dictionary<uint, int> cats)
        {
            var res = new Dictionary<uint, (int, long)>();
            long ud = Ud();
            if (ud == 0) return res;
            var boxes = new Dictionary<int, byte[]>();
            foreach (var id in ids)
            {
                if (!cats.TryGetValue(id, out int cat) || !BoxCat(cat, out _, out _)) continue;
                if (!boxes.TryGetValue(cat, out var box))
                {
                    box = ReadBoxCat(ud, cat);
                    if (box == null) continue;
                    boxes[cat] = box;
                }
                long have = 0;
                for (int i = 0; i < box.Length / 0x10; i++)
                    if (BitConverter.ToUInt32(box, i * 0x10 + 8) == id) have += BitConverter.ToInt32(box, i * 0x10 + 0xC);
                res[id] = (cat, have);
            }
            return res;
        }
    }
}
