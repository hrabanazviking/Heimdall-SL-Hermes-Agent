# HB-13 — HUD Library + Dialog Study Notes

Read-only study, 2026-12-08. Source tree studied: `~/heimdall/heimdall-core` (READ-ONLY, HB-12 in flight there). Library evidence: reflection over the pinned NuGet assembly + the pinned upstream source tag `v2.6.4` of `github.com/cinderblocks/libremetaverse` (fetched read-only to /tmp/hb13r for line-level citation). No code changed anywhere.

## 1. Project setup — LibreMetaverse pin

- **VERDICT: LibreMetaverse 2.6.4, pinned, REAL.**
- `Heimdall.Core.csproj` (line 19): `<PackageReference Include="LibreMetaverse" Version="2.6.4" />`, target `net8.0`. The csproj header comment states the pin is deliberate: the architecture corpus targets 2.6.4, its API surface was verified by reflection on the build host 2026-10-29, and the 3.x line (which split the packages) is NOT targeted — do not bump without a corpus-wide review.
- No `packages.lock.json`; the resolved graph is in `obj/project.assets.json` (`libremetaverse/2.6.4`, plus `libremetaverse.types/2.6.4` and `libremetaverse.structureddata/2.6.4`).
- Assemblies on disk (no source checkout of the library exists on this machine):
  - NuGet cache: `~/.nuget/packages/libremetaverse/2.6.4/lib/net8.0/LibreMetaverse.dll` (+ `.xml` doc file; also netstandard2.0/net9.0/net10.0 flavours). Types/StructuredData DLLs in the sibling `libremetaverse.types` / `libremetaverse.structureddata` cache folders.
  - Published copies: `~/heimdall/core-publish*/LibreMetaverse.dll` (several publish bundles).
  - Quirk worth knowing: the 2.6.4 assembly reports `AssemblyVersion 2.5.0.0` in event-handler type strings (upstream versioning lag) — the package version is genuinely 2.6.4.

## 2. ScriptDialog in LibreMetaverse 2.6.4

### 2a. The event — REAL

- Manager: **`GridClient.Self` — `OpenMetaverse.AgentManager`**.
- Event: **`AgentManager.ScriptDialog`** — `event EventHandler<ScriptDialogEventArgs>` (AgentManager.cs:95-98 in tag v2.6.4; XML doc member `E:OpenMetaverse.AgentManager.ScriptDialog`: "Raised when a scripted object sends a dialog box containing possible options an agent can respond to").
- Wiring inside the library: the AgentManager constructor registers `Client.Network.RegisterCallback(PacketType.ScriptDialog, ScriptDialogHandler)` (AgentManager.cs:851); `ScriptDialogHandler` (AgentManager.PacketHandlers.cs:183-207) parses the `ScriptDialogPacket` and raises the event. If nobody subscribes, the handler returns immediately — dialogs are silently dropped today because the Core never subscribes (see §6).
- `ScriptDialogEventArgs` (AgentManager.EventArgs.cs:74-99; confirmed identical by reflection on the pinned DLL). All get-only properties, constructor order `(message, objectName, imageID, objectID, firstName, lastName, chatChannel, buttons, ownerID)`:
  - `string Message` — the dialog text.
  - `string ObjectName` — name of the object/HUD showing the dialog.
  - `UUID ImageID` — dialog image texture (may be Zero).
  - `UUID ObjectID` — the object's UUID (the value a reply must carry).
  - `string FirstName` / `string LastName` — the object OWNER's name, split (from the packet's Data block; this is how the handler fills them).
  - `int Channel` — the dialog listen channel (packet field `ChatChannel`). Can be any int, commonly negative for HUDs.
  - `List<string> ButtonLabels` — button labels in packet order; index in this list = button index for the reply.
  - `UUID OwnerID` — object owner's UUID (from the packet's OwnerData block; `UUID.Zero` if the block is absent).

### 2b. The reply — REAL, dedicated packet method

- **`AgentManager.ReplyToScriptDialog(int channel, int buttonIndex, string buttonLabel, UUID objectID)`** (AgentManager.Chat.cs:365-384, tag v2.6.4).
- It builds a **`ScriptDialogReplyPacket`** — AgentData{AgentID, SessionID} + Data{`ButtonIndex = buttonIndex`, `ButtonLabel = Utils.StringToBytes(buttonLabel)`, `ChatChannel = channel`, `ObjectID = objectID`} — and sends it via `Client.Network.SendPacket(reply)`.
- So a correct dialog answer needs all four values from the event: `e.Channel`, the chosen index into `e.ButtonLabels`, that label string, and `e.ObjectID`. There is no simulator parameter (unlike `ScriptQuestionReply`); it goes to the current sim.
- Related but different: `ScriptQuestion` / `ScriptQuestionReply(simulator, itemID, taskID, ScriptPermission)` is the llRequestPermissions flow — NOT the dialog flow. Do not confuse them.

### 2c. Text-box dialog variant (llTextBox) — NO DISTINCT API; same event, same reply

- **VERDICT: no separate text-box type/event/method exists in 2.6.4.** A case-insensitive search for `textbox` over the entire v2.6.4 source tree returns zero hits; there is no `ScriptTextBox*` packet class, event, or EventArgs in the pinned assembly either (reflection scan).
- On the wire, llTextBox arrives as the same `ScriptDialogPacket`, so it surfaces through the same `Self.ScriptDialog` event. Nothing in `ScriptDialogEventArgs` flags "this is a text box" — no boolean, no field. At this API level a text-box dialog is indistinguishable from a button dialog except by convention (the sending script's message/channel, and the sim presenting it as a text entry).
- How it is answered: the typed text goes back as the reply label — `ReplyToScriptDialog(e.Channel, 0, typedText, e.ObjectID)` (button index 0, label = the entered text). Equivalently, plain chat on the dialog channel reaches a script's `listen()` handler (see §4), which is how text-box scripts normally listen; but the dedicated reply packet above is the exact dialog-answer mechanism.

## 3. Touch (programmatic grab/click) — REAL, via ObjectManager.ClickObject

- **VERDICT: REAL.** `OpenMetaverse.ObjectManager` (i.e. `GridClient.Objects`):
  - `void ClickObject(Simulator simulator, uint localID)` — marked `[Obsolete]` in favour of the async form, but functional (it blocks on the async implementation).
  - `Task ClickObjectAsync(Simulator simulator, uint localID, CancellationToken cancellationToken = default)`
  - Full-surface overloads (sync + async): `ClickObject(simulator, localID, Vector3 uvCoord, Vector3 stCoord, int faceIndex, Vector3 position, Vector3 normal, Vector3 binormal)`.
  - Source: ObjectManager.cs:1133-1250 (tag v2.6.4). `ClickObjectAsync` sends an **`ObjectGrabPacket`** (AgentData + ObjectData{LocalID, GrabOffset=Zero} + one SurfaceInfo block carrying UV/ST/face/position/normal/binormal), waits 50 ms (`Task.Delay(50)`, degrab is sent even on cancellation), then sends an **`ObjectDeGrabPacket`** with the same LocalID + SurfaceInfo. That grab+degrab pair IS the SL "touch" — it fires the object's `touch_start`/`touch_end` LSL events.
- Addressing caveat (the real constraint): touch is addressed by **simulator + per-region LocalID (uint)**, NOT by UUID. To touch an attachment/HUD you must first resolve its LocalID in the current sim — e.g. `ObjectManager.GetPrimitive(Simulator, uint localID, UUID fullID, bool createIfMissing)` (ObjectManager.cs:2761) / the `Simulator.ObjectsPrimitives` dictionary, or `RequestObjectPropertiesFamily(simulator, objectID)` (ObjectManager.cs:2069) for properties. The Core already consumes `Objects.ObjectProperties` (SlSession.cs:159, the `ObjectInfo` event) but does not currently track primitives/localIDs — a touch feature needs that resolution step added; the library itself provides everything required.
- What is UNAVAILABLE: there is no `TouchObject`, no UUID-addressed touch method, and no attachment-specific touch helper anywhere in the 2.6.4 API surface (reflection + source grep: the only grab surface is ClickObject/ObjectGrab above). Also note the simple overload touches with all-zero surface info (face 0, zero UV/ST/position) — fine for ordinary touch-activated HUDs/objects; scripts that read `llDetectedTouchUV/ST/Face` need the full overload with real values.

## 4. The Core's `say` command — arbitrary channels ALREADY work end-to-end

- **VERDICT: REAL, no clamping anywhere in the Core path.**
- `CommandProcessor.cs:47-52`: `case "say" / case "chat"` calls `_session.SendChat(Str(wire,"msg"), Int(wire,"channel",0), Str(wire,"type","normal"))`. `Int()` (lines 157-158) is a plain `TryGetValue<int>` with fallback 0 — no range check, no clamp, negative values pass through untouched.
- `SlSession.SendChat` (SlSession.cs:267-280): only gate is `not_logged_in`; it maps the type string (whisper/shout/start_typing/stop_typing, default Normal) and calls `_client.Self.Chat(message, channel, type, true)` with the channel verbatim.
- Library side (`AgentManager.Chat`, AgentManager.Chat.cs:128-155): channel >= 0 → `ChatFromViewerPacket` with `ChatData.Channel = channel` verbatim. Channel < 0 → `ChatOnNegativeChannel`: sends a `ScriptDialogReplyPacket` with `ChatChannel = channel`, `ButtonIndex = 0`, `ButtonLabel = message` (chunked at `MaxScriptDialogLabelSize`), and — note the quirk — `ObjectID = AgentID` (the agent's own UUID, since there is no dialog object). Either way, an arbitrary non-zero (including negative) channel reaches the wire today with zero Core changes. (The RLV path already relies on this: `SlSession.ChatOnChannel`, SlSession.cs:779-780, calls `Self.Chat` the same way.)
- SimulatedSession parity (`SimulatedSession.SendChat`, SimulatedSession.cs:70-88): accepts any channel, returns `not_logged_in` when logged out, silently accepts typing signals, and otherwise echoes a fixture `ChatReceived` event whose `["channel"]` field is set to the channel it was given — i.e. the fixture preserves the channel end-to-end (better than the real session's inbound echo, which hardcodes channel 0 because `ChatEventArgs` carries no channel — SlSession.cs:91). A `say` on a HUD's dialog channel is therefore provable in simulated mode today.

## 5. Events path — how a ScriptDialog event must ride to the bridge

- Mechanism (all in the Core):
  1. A session raises `ISlSession.EventEmitted` (`Action<JsonObject>`) — ISlSession.cs:17.
  2. `CoreHost` (CoreHost.cs:25) subscribes it straight to the IPC layer: `_session.EventEmitted += _ipc.Broadcast;`
  3. `IpcServer.Broadcast` (IpcServer.cs:100-117) serialises the object as ONE line of UTF-8 JSON + `\n` (NDJSON) and writes it to every connected event-socket client. The event socket is a Unix domain socket: `CoreConfig` defaults — command socket `/tmp/heimdall.sock` (env `HEIMDALL_CMD_SOCK`), event socket = command path + `.events` (env `HEIMDALL_EVENT_SOCK`). The Python bridge connects once and reads lines (IpcServer.cs:8-15 header comment).
- Format (§7.3 wire objects, per ISlSession.cs:10-12): a flat JSON object whose `"event"` key carries the Core event name; the Python Bifröst side normalises Core names onto canonical seam names. The name is stamped by each session's private `Emit(name, payload)` helper, which sets `payload["event"] = name` before invoking (SlSession.cs:73-77; SimulatedSession.cs:41-46 additionally stamps `"simulated": true` on every event).
- Existing examples in `SlSession.WireEvents()` (SlSession.cs:81-175): `ChatReceived` {from, from_uuid, msg, channel, type, source_pos}, `IMReceived`/`GroupChatReceived` {from, from_uuid, msg, timestamp}, `RegionChanged`, `Disconnected`, `FriendOnline/Offline`, `AppearanceChanged`, `ObjectInfo`, `TeleportProgress`; plus `LoginSuccess`/`LoginFailed` and 1 Hz `SelfPositionUpdated`.
- **Where a dialog event slots in:** inside `SlSession.WireEvents()` beside the `ChatFromSimulator` subscription — subscribe `_client.Self.ScriptDialog += (_, e) => Emit("ScriptDialogReceived", new JsonObject { ... })`. No IpcServer/CoreHost/bridge-transport change is needed; it rides the identical NDJSON line format. Suggested fields, mirroring ChatReceived naming: `from` = object name (or owner name FirstName+LastName), `object_name`, `object_uuid` = e.ObjectID, `owner_uuid` = e.OwnerID, `msg` = e.Message, `channel` = e.Channel, `buttons` = JsonArray of e.ButtonLabels, `image_uuid` = e.ImageID.

## 6. ISlSession — where DialogReply + the dialog event slot in

- The interface today (ISlSession.cs:14-74): the single `EventEmitted` event; properties `LoggedIn`, `Simulated`, `AgentName`, `AgentUuid`, `RegionName`; methods `Login()`, `Logout()`, `SendChat(message, channel, chatType)`, `SendIM`, `SendGroupIM`, `Teleport`, `Sit`, `Stand`, `WearOutfit`, `UnwearOutfit`, `RlvOutfits()`, `OutfitPicture(folder)` (HB-12), `RlvStatus()`, `Status()`, `VoiceInfo()`, `WalkTo(...)`, `Follow(...)`, `StopMove()`. Convention: command methods return `string?` — null on success, otherwise a seam error string (`not_logged_in`, `invalid_uuid`, …). **There is currently no dialog subscription anywhere**: neither SlSession nor SimulatedSession references `ScriptDialog` at all (grep over src/ is empty) — HUD dialogs shown to Yrsa today are dropped by the library handler for want of a subscriber.
- Slotting in, following the house pattern exactly:
  - Interface: add `string? DialogReply(int channel, int buttonIndex, string buttonLabel, string objectUuid);` beside `SendChat`. (Text-box answers reuse the same method with buttonIndex 0 and the typed text as the label — §2c.)
  - `SlSession`: implement via the existing `TryUuid` helper pattern (as in SendIM/Sit) → `_client.Self.ReplyToScriptDialog(channel, buttonIndex, buttonLabel, uuid)`, gated on `_loggedIn` returning `"not_logged_in"`, bad UUID returning `"invalid_uuid"`. Subscribe the inbound event in `WireEvents()` (§5).
  - `SimulatedSession`: implement `DialogReply` with the same `not_logged_in` gate and, for fixture parity, `Emit` a `ScriptDialogReceived`-echo or a dialog-reply acknowledgement stamped simulated (its `Emit` adds `"simulated": true` automatically); a fixture inbound dialog can likewise be emitted so the bridge path is provable offline, exactly as SendChat's fixture ChatReceived does.
  - `CommandProcessor`: add `case "dialog_reply":` beside `say`, reading `channel` (Int), `button_index` (Int), `label` (Str), `object_uuid` (Str) and returning `{["sent"] = failure == null}` — no other plumbing changes; CoreHost and IpcServer are untouched.

## Verdict summary

| Capability | Verdict |
|---|---|
| LibreMetaverse 2.6.4 pinned + assemblies on disk | REAL |
| ScriptDialog event (Self.ScriptDialog / ScriptDialogEventArgs) | REAL |
| Dialog reply (Self.ReplyToScriptDialog → ScriptDialogReplyPacket) | REAL |
| Distinct text-box dialog API | UNAVAILABLE — same event + reply, label carries the text |
| Programmatic touch (Objects.ClickObject[Async] → ObjectGrab/ObjectDeGrab) | REAL — but addressed by sim + LocalID, never by UUID |
| `say` on arbitrary (incl. negative) channels, end-to-end today | REAL — no clamping in CommandProcessor, SlSession, or the library |
| Dialog surfacing over the existing events socket | REAL path exists — one new Emit in SlSession.WireEvents; nothing wired today |
