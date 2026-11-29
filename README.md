# Meld Ticket 40 (MeldTicket40) 1.1.0

At the Elder Melder, uses up to 40 melding tickets at once, without the number selector. The results in the appraisal box that follows are also received and the box is closed for you, but only when they all fit into your item box; it never sells.

## What it does

- At the Elder Melder, choose a melding ticket (Steel, Silver, Gold or Astral) and press Decide: instead of opening the number selector, the mod sets the number to up to 40 at once. If you have fewer than 40 of that ticket in your item box, it uses all of them.
- The game then goes on as usual: its two Yes/No confirmations, then it uses the tickets, saves and shows the results. The result is the same as choosing that number in the selector yourself. The mod does not answer the confirmations.
- For a meld whose number the mod set, it also goes through the appraisal box that follows. Only when every result fits into your item box does it receive them all and close the box. If they do not all fit, it does nothing and tells you in chat.
- It never sells. The chat shows how many tickets are used and how many items were put into the item box.

## Requirements

- Monster Hunter: World: Iceborne (PC / Steam), game version 15.23 (build 421810).
- SharpPluginLoader 2.0.0 (https://github.com/Fexty12573/SharpPluginLoader) and the .NET 8 runtime. With another version of SharpPluginLoader some features may switch themselves off.

## Installation

1. Install SharpPluginLoader 2.0.0 first.
2. Extract the zip into the game folder (the folder that contains `MonsterHunterWorld.exe`), so that `nativePC\plugins\CSharp\MeldTicket40\MeldTicket40.dll` exists.
3. The config file `nativePC\plugins\CSharp\MeldTicket40\MeldTicket40.json` is created on the first start. Edit it while the game is closed.

## Usage

- Move the cursor to a ticket, press Decide, and answer Yes to both confirmations. If you answer within 30 s of the number being set, the mod goes through the appraisal box. If it takes longer, the appraisal box of that meld is left to you, with no chat line.
- Hold `Shift` (default key, left or right) while you press Decide to get the game's normal number selector. `Shift` is also the keyboard sprint key, so pressing Decide while sprinting with `Shift` also opens the normal selector.
- The key is a keyboard key only. To get the normal selector when playing with a controller, hold `Shift` on the keyboard or set `Enabled` to `false`.
- To go through the appraisal box yourself (to sell or to look at the results), press `Shift` at any time from the number being set until the box is closed. The box of that meld is also left to you if you receive a result, press "Receive All" or sell before the mod has received.

## Settings

| Setting | Default | Description |
|---|---|---|
| `Name` | `"MeldTicket40"` | Plugin name used by SharpPluginLoader. Do not change. |
| `Version` | `"1"` | SharpPluginLoader's config-format field, not the mod version. Do not change. |
| `Enabled` | `true` | `false`: every Decide opens the normal number selector. |
| `MaxTickets` | `40` | Most tickets used per meld, `1`-`40`. Other values are treated as `1` or `40`. |
| `HoldKeyForNormal` | `"Shift"` | Key that opens the normal number selector while held at Decide; held at any time from the meld until the appraisal box is closed, it leaves that box to you. `"Shift"`, `"Ctrl"` or `"Alt"` (left or right), a SharpPluginLoader key name (for example `"LeftShift"` or `"F6"`), or `""` / `"None"` for no key. A name that is not understood is treated as `Shift`. Keyboard keys only. |
| `ChatMessage` | `true` | Chat lines: the number of tickets used, at most one line per appraisal box (items put into the item box, or why the box was left to you), and a line when the mod or its appraisal box part turns itself off for safety. |
| `Language` | `"en"` | Language of the chat lines: `"en"` English, `"ja"` Japanese. Any other value is English. |
| `WriteLog` | `false` | `true`: write a log file to `nativePC\plugins\CSharp\MeldTicket40\logs\`. A new file is made at every start; old files are not deleted. |
| `BoxAuto` | `true` | After a meld whose number the mod set, receive all results into the item box when they all fit, then close the box. Never sells. `false`: the box works as in the unmodded game. |
| `BoxSkipAppraisal` | `true` | `true`: receive without appraising (the results are already decided; appraising only changes what is shown). `false`: appraise first, then receive (a little slower). |
| `BoxStableFrames` | `12` | Frames the box must stay unchanged, with its animation finished, before each step. `1`-`600`. |
| `BoxStableMs` | `200` | Milliseconds of the same wait, on top of `BoxStableFrames`. `0`-`10000`. |
| `BoxDryRun` | `false` | Test aid. `true`: the log file says what the mod would do, but it does nothing to the box; you go through it yourself. Also writes the log file when `WriteLog` is `false`. |

## Multiplayer

The mod gives no gameplay advantage and sends nothing over the network itself. It only uses your own tickets in your own melding menu, through the game's usual steps.

## Known issues

- With a mod that answers Yes/No questions automatically (an auto-confirm mod), one press of Decide uses up to 40 tickets and the game saves at once. There is no chance to back out.
- When you go through the appraisal box yourself, the game's sell question can appear in some states. If an auto-confirm mod answers it, items may be sold without asking you.
- If the mod's check finds that every result fits but the game still refuses part of them when the mod receives, that part stays in the appraisal box. The box cannot be closed until it is empty, so the rest has to be sold with the game's own sell button.

## Works well with

- SteamAutoPress (plays the Steamworks minigame for you and speeds it up): both take over repeated tasks in the hub, so together they save you more of that work.

## Uninstallation

Close the game and delete the folder `nativePC\plugins\CSharp\MeldTicket40`.

## Disclaimer

- This is an unofficial mod. It is not affiliated with Capcom or Nexus Mods. Monster Hunter is a trademark of Capcom Co., Ltd.
- The mod reads and writes values in the game's memory while the game runs. Back up your save data and use it at your own risk.
- The software is provided "as is", without warranty of any kind (see `LICENSE`). The author is not responsible for any damage resulting from its use.

## Credits

- SharpPluginLoader by Fexty (MIT License): https://github.com/Fexty12573/SharpPluginLoader

## Building from source

1. Install the .NET 8 SDK.
2. Copy `SharpPluginLoader.Core.dll` from `<game>\nativePC\plugins\CSharp\Loader\` into a folder named `ref` next to `MeldTicket40.csproj` (or pass the folder with `-p:SplRefDir=<folder>/`).
3. Run `dotnet build -c Release`. The plugin is written to `bin\Release\net8.0\MeldTicket40.dll`.

## License

MIT License, Copyright (c) 2026 LoneWolfYamamoto. See `LICENSE` (`LICENSE.txt` in the zip).

Source: https://github.com/LoneWolfYamamoto/MeldTicket40

## 日本語

**錬金チケット最大 40 枚一括使用＋鑑定BOX 自動受け取り**

調査団の錬金術で、錬金チケットを枚数選択なしで最大 40 枚まとめて使います。続く鑑定BOX も、結果が全部アイテムボックスに入るときだけ自動で受け取って閉じます。売却はしません。

### 概要

- 調査団の錬金術で錬金チケット（鋼・銀・金・天）を選んで決定を押すと、枚数選択画面を出さずに、最大 40 枚をまとめて使う枚数にします。アイテムボックスのそのチケットが 40 枚より少ないときは、全部を使います。
- その後はいつもどおり、はい/いいえの確認が 2 回出てから、チケットを使ってセーブし、結果が出ます。結果は枚数選択画面で同じ枚数を選んだときと同じです。この MOD は確認に答えません。
- この MOD が枚数を決めた錬金では、続く鑑定BOX も自動で進めます。結果が全部アイテムボックスに入るときだけまとめて受け取り、鑑定BOX を閉じます。入りきらないときは何もせず、チャットで知らせます。
- 売却はしません。使う枚数と、アイテムボックスに入れた個数をチャットに出します。

### 使い方

- チケットにカーソルを合わせて決定し、2 回の確認で、はいを選びます。枚数が決まってから 30 秒以内に答えれば、鑑定BOX は MOD が進めます。30 秒を超えると、その回の鑑定BOX はチャットの通知なしで手動になります。
- Shift（初期キー。左右どちらでも可）を押したまま決定すると、通常の枚数選択画面になります。Shift はキーボードのダッシュキーでもあるので、Shift でダッシュしたまま決定しても通常画面になります。
- このキーはキーボード専用です。パッドで通常画面を使うときは、キーボードの Shift を押したままにするか、`Enabled` を `false` にします。
- 鑑定BOX を自分で進めたいとき（売りたいとき、結果を見たいとき）は、枚数が決まってから鑑定BOX を閉じるまでの間に Shift を押します。MOD が受け取る前に、自分で結果を受け取ったとき、全て受け取るボタンを押したとき、結果を売ったときも、その回は手動になります。

### 主な設定

- `Enabled`（初期値 `true`）：`false` で毎回通常の枚数選択画面になります。
- `MaxTickets`（初期値 `40`）：1 回に使う最大枚数です。1〜40 で決めます。
- `HoldKeyForNormal`（初期値 `"Shift"`）：通常画面にするキーで、鑑定BOX を手動にするキーも兼ねます。`"Ctrl"`、`"Alt"`、SharpPluginLoader のキー名（`"F6"` など）、キーなしの `"None"` も使えます。
- `Language`（初期値 `"en"`）：チャットの言語です。`"ja"` で日本語になります。
- `BoxAuto`（初期値 `true`）：`false` で鑑定BOX は MOD なしと同じ動きになります。
- `BoxSkipAppraisal`（初期値 `true`）：鑑定を省いて受け取ります。`false` で鑑定してから受け取ります（少し遅くなります）。

全設定は上の英語の Settings の表にあります。

### マルチプレイ

- 有利になる機能はなく、MOD から通信も送りません。自分のチケットを自分の錬金画面で、ゲームのいつもの流れで使うだけです。

### 注意点

- 確認に自動で答える MOD と併用すると、決定 1 回で最大 40 枚を使い、すぐセーブまで進みます。途中でやめられません。
- 鑑定BOX を手動で進めるときは、状態によってゲームの売却確認が出ます。確認に自動で答える MOD がこれに答えると、聞かれないまま売却されることがあります。
- MOD が全部入ると判断して受け取ったのに、ゲームが一部を受け付けなかったときは、その分が鑑定BOX に残ります。鑑定BOX は空になるまで閉じられないので、残りはゲームの売却ボタンで売ることになります。

### おすすめの組み合わせ

- SteamAutoPress（蒸気機関管理所のミニゲームを自動でプレイし、高速化する MOD）：どちらも拠点での繰り返し作業なので、まとめて手間を減らせます。

### クレジット

- SharpPluginLoader（Fexty、MIT License）：https://github.com/Fexty12573/SharpPluginLoader

### 必要なもの

- Monster Hunter: World: Iceborne（PC / Steam）ver. 15.23（build 421810）
- SharpPluginLoader 2.0.0（https://github.com/Fexty12573/SharpPluginLoader）と .NET 8 ランタイム。ほかの版では一部の機能が止まることがあります。

### 導入

- SharpPluginLoader 2.0.0 を先に導入します。
- zip をゲームフォルダ（`MonsterHunterWorld.exe` のある場所）に展開し、`nativePC\plugins\CSharp\MeldTicket40\MeldTicket40.dll` の位置に置かれるようにします。
- 設定ファイル `nativePC\plugins\CSharp\MeldTicket40\MeldTicket40.json` は初回起動時に作られます。編集はゲームを閉じてから行ってください。

### 削除

- ゲームを閉じて `nativePC\plugins\CSharp\MeldTicket40` フォルダを削除します。

### 注意

- 非公式の MOD です。Capcom および Nexus Mods とは関係ありません。Monster Hunter は株式会社カプコンの商標です。
- ゲームの実行中にメモリ上の値を読み書きします。セーブデータのバックアップを取り、自己責任でお使いください。
- 無保証です。使用によって生じた損害について、作者は責任を負いません。

### ライセンス

- MIT License（Copyright (c) 2026 LoneWolfYamamoto）。ソース：https://github.com/LoneWolfYamamoto/MeldTicket40
