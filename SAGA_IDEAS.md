# Sága's repository improvement ideas

**Sága | RuneForgeAI Research Skald**

Cumulative dated proposals from read-only daily repository reviews. These are suggested improvements, not accepted implementation plans, observed incidents, or tests already performed. Historical pins are provided where available; omitted pins were not recorded in the staged section. A short list or no qualifying proposal reflects review and evidence limits.

## 2026-12-16

Head `d436da35`; scope: README only for this pass.

1. Cross-Platform Pledge: add a tested-platform matrix distinguishing documented interest from a passing smoke test; require one linked result per verified row.
2. Distribution and Privacy Position: add a no-account synthetic setup walkthrough; check links and documented dependencies on clean environments.

## 2026-12-17

1. Runtime.build: factor dependency assembly into named constructors so offline tests can substitute one component; verify an event reaches a stub sink.
2. Runtime.start: preserve a structured per-component startup state; mock failure after first component and assert rollback status identifies it.
3. Runtime.stop: bound and report shutdown phase durations separately; check a stalled fake event pump is reported distinctly.
4. Runtime.started: define state while stop is in progress; verify start, stopping and stopped transitions in a controlled thread fixture.
5. dispatch_core_event: count recognized, ignored and malformed event classes without printing body text; verify redacted diagnostics in a malformed fixture.
6. start_event_pump: expose an opt-in idle timeout to signal stale test sources; use a fake clock and no live connection.
7. load_sink: return resolved sink name in startup metadata after construction; compare two offline stub factories.
8. _env_flag_from: test normalized accepted spellings and distinguish undocumented values in diagnostics; compare empty, true, and typo values.
9. matches_settlement: table-test unknown versus explicit intended recipient; check unrelated debts stay pending.
10. find_settlement_candidate: specify first/oldest ordering for equally eligible entries and pin it with input permutations.

## 2026-12-18

1. Cross-platform pledge: add a platform-by-component verification grid; have an unsupported OS show untested rather than supported.
2. README integration description: version the avatar-to-agent message example; validate a synthetic payload against the example's declared version.

## 2026-12-19

Default branch `development` at [`d436da35f603`](https://github.com/hrabanazviking/Heimdall-SL-Hermes-Agent/tree/d436da35f6036bc66b3f616a150f8f615b2355c1); active.

1. README license section: mark whether reuse applies independently to docs and code; check package metadata cannot label undecided material as licensed by default.
2. README privacy section: attach a synthetic connection diagram with retained-versus-transient message annotations; validate every arrow's handling is described.

## 2026-12-20

Default branch `development` at [`d436da35f603`](https://github.com/hrabanazviking/Heimdall-SL-Hermes-Agent/tree/d436da35f6036bc66b3f616a150f8f615b2355c1); active.

1. README Cross-Platform Pledge: distinguish target platforms from one observed setup in a compatibility table; check that every "verified" entry records the client version and a reproducible smoke-check result.
2. README What is This?: add an example inventory of prerequisites labeled client-side versus agent-side; check a first-time reader can identify where each prerequisite needs to be installed without following an external link.

## 2026-12-21

Default branch `development` at [`d436da35f603`](https://github.com/hrabanazviking/Heimdall-SL-Hermes-Agent/tree/d436da35f6036bc66b3f616a150f8f615b2355c1); active.

1. README What is This?: turn the body/realm/mind distinction into a three-stage offline health vocabulary with an example of each stage failing independently; check a mocked connected realm with an unavailable mind isn't described as a login failure.
2. .gitignore user-data guard: add a synthetic ignore-policy fixture covering session subdirectories and database suffixes plus explicitly shareable documentation paths; verify expected tracked/ignored classifications without using actual user data.

## 2026-12-22

Default branch `development` at [`d436da35f603`](https://github.com/hrabanazviking/Heimdall-SL-Hermes-Agent/tree/d436da35f6036bc66b3f616a150f8f615b2355c1); active.

1. KnownAvatars.learn: expose a collision outcome distinct from ordinary learning when a display name changes hands, so downstream UI can show that an old lookup is no longer authoritative; verify rename and reuse events separately.
2. KnownAvatars.learn: add an explicit last-observed sequence to each mapping and require ordered observations when updating it, so queued event delivery cannot undo a newer rename; check a deliberately reordered synthetic event pair.
3. KnownAvatars: add a read-only snapshot API returning pairs from one consistent observation, so diagnostics do not reconstruct inconsistent mappings through separate lookups; verify the two directions agree after successive renames.
4. Interaction in channels.py: define validation at the event-to-interaction boundary for unknown channel and classification names, keeping stored observations auditable; check one unknown and three legitimate channel fixtures.
5. Interaction.timestamp and received_at: document and expose the observed-clock distinction in a UI formatter without sorting across unrelated time domains; verify missing grid timestamps still render with receipt time.
6. debt.py find_settlement_candidate: permit returning the matched sequence position alongside the object, avoiding a second scan or ambiguity for equal dataclass values; check distinct records having identical fields settle independently.

## 2026-12-23

Default branch `development` at [`d436da35f603`](https://github.com/hrabanazviking/Heimdall-SL-Hermes-Agent/tree/d436da35f6036bc66b3f616a150f8f615b2355c1); active.

1. HeimdallRuntime.start_event_pump: make a second start while an existing pump lives return the existing handle or a typed refusal, preserving single delivery; check two consecutive starts with a fake iterator produce one consumer.
2. HeimdallRuntime.start_event_pump: reset the recorded pump exception on an explicitly accepted restart while retaining the previous failure in a separate bounded history; simulate a failed iterator followed by a successful one.
3. HeimdallRuntime.stop: define how to wake a blocked transport iterator and join the pump without indefinite wait, preventing an old producer from surviving a new lifecycle; check stop while a synthetic transport blocks on a test event.
4. HeimdallRuntime.build: apply the same callable-interface validation to an explicitly supplied sink as to the factory result, so wiring defects become configuration errors early; compare a harmless invalid object passed through both routes.
5. HeimdallRuntime.start_event_pump: construct the canonical event envelope with its event identity after payload merging or use separate envelope fields, preserving the dispatch type when benign data includes an event-named attribute; replay two synthetic event envelopes and verify their identities.
6. runtime.py start_event_pump: give a cleanly exhausted iterator its own terminal status instead of leaving a stale running impression; feed a finite offline event list and query the status after its last item.
7. runtime.py __exit__: make shutdown failure handling preserve the original body exception when cleanup also fails, improving diagnostic quality; exercise a mock server with separately injected body and cleanup exceptions.

## 2026-12-24

Default branch `development` at [`d436da35f603`](https://github.com/hrabanazviking/Heimdall-SL-Hermes-Agent/tree/d436da35f6036bc66b3f616a150f8f615b2355c1); active.

1. channels.py EVENT_CHANNELS: wrap the exported canonical mapping in a read-only mapping so consumers cannot accidentally reclassify inbound conversations globally; attempt mutation in a unit test and verify canonical mappings remain stable.
2. channels.py KnownAvatars: provide a bounded explicit clear/reset method for transport session changes, allowing the caller to discard mappings that are no longer valid in the new session; simulate two separate observations and a reset without grid access.
3. channels.py KnownAvatars.name_for and uuid_for: validate the interface accepts only the declared string-or-None inputs rather than implicitly stringifying arbitrary objects, so a numeric identifier cannot be mistaken for a previously observed string; exercise types in table tests.
4. debt.py matches_settlement: introduce a typed explanation result for channel mismatch, missing identity and exact match alongside the boolean API, letting a diagnostics screen explain unsettled events without message text; test all branches with fictional interactions.
5. debt.py find_settlement_candidate: enforce a documented no-op for empty owed sequences with unknown channel and add a test that mixed public, direct and group interactions are not mutated when none match, preserving inbox integrity.
6. channels.py Interaction: use slots on the frozen dataclass if compatibility tests allow, reducing per-record overhead in long conversational buffers; compare construction and serialization behavior using synthetic records.

## 2026-12-25

Default branch `development` at [`d436da35f603`](https://github.com/hrabanazviking/Heimdall-SL-Hermes-Agent/tree/d436da35f6036bc66b3f616a150f8f615b2355c1); active.

1. conversations.py Utterance and thread: make returned records immutable or return detached immutable value snapshots, since copying the outer list does not detach its mutable elements; modify a synthetic returned entry and verify a subsequent read remains unchanged.
2. conversations.py _payload_timestamp: reject booleans and nonfinite numeric timestamps consistently, recording fallback to arrival time as a distinct timestamp provenance; table-test valid epoch, ISO, NaN and malformed inputs.
3. conversations.py _payload_timestamp: define a policy for timezone-free ISO timestamps instead of allowing host-local interpretation; compare the same synthetic string under two process timezone fixtures.
4. conversations.py ingest_event: distinguish display-name fallback from verified resident identity in the entry metadata so a later rename does not silently imply stable identity; verify two fictional residents with equal display names are not conflated when stable IDs are available.
5. conversations.py thread: expose bounded reverse-window retrieval with an arrival sequence cursor, reducing list copying for a growing thread without changing historical ordering; check overlapping pages produce no duplicate or skipped fictional entries.
6. conversations.py entry_count: maintain an exact counter updated only after accepted append and purge, making status constant time; compare reference recount after mixed synthetic append and purge histories.
7. conversations.py ingest_event: label missing group identity explicitly as unresolved and avoid presenting the placeholder as an established group label; verify two unresolved events cannot masquerade as identified group histories.
8. conversations.py record_outbound: validate declared text and peer types before conversion rather than accepting arbitrary object stringifications, keeping stored utterances meaningful; table-test ordinary strings, absent values and synthetic lists.

## 2026-12-26

Default branch `development` at [`d436da35f603`](https://github.com/hrabanazviking/Heimdall-SL-Hermes-Agent/tree/d436da35f6036bc66b3f616a150f8f615b2355c1); active.

1. offers.py OffersQueue.record: validate finite positive duration for explicit, payload and per-kind TTLs before consuming an offer sequence number; table-test negative, zero, infinity and normal durations using a fake clock.
2. offers.py OffersQueue.record: copy nested payload containers into queue-owned values rather than retaining caller aliases, so a later caller edit cannot change the held offer; test a synthetic nested field and subsequent stored lookup.
3. offers.py OffersQueue.expire: explicitly document inclusive versus exclusive expiry, using a single supplied clock reading for boundary operations; test equal-to-deadline and immediately-after-deadline fixtures.
4. offers.py OffersQueue.history: add a bounded diagnostic window with explicit omitted-count rather than an ever-growing in-memory resolved list, preserving an opt-in durable audit boundary; check ordered results after many fake expiries.
5. offers.py PendingOffer: return a detached read-only snapshot to callers of get, pending and history, keeping mutable lifecycle state owned by the queue; check a caller's attempted edit cannot alter subsequent retrieval.
6. offers.py OffersQueue.pending: add deterministic ID tie-breaks on same-timestamp entries and define ordering behavior in docs; test a fake clock that returns one value for a batch of records.
7. offers.py OffersQueue.build_resolution_command: bind construction and later confirmation to an explicit receipt identity so a stale local acknowledgement cannot be confused with an unrelated decision; test distinct synthetic receipts and mismatched confirmation without sending any command.
8. offers.py OffersQueue.ingest_event: validate payload and sender field types at ingest before string conversion, returning one typed diagnostic on malformed fixture data without disrupting other queue records.

## 2026-12-27

Default branch `development` at [`d436da35f603`](https://github.com/hrabanazviking/Heimdall-SL-Hermes-Agent/tree/d436da35f6036bc66b3f616a150f8f615b2355c1); active.

1. heimdall-api/heimdall/voice/chunker.py SentenceChunker._boundary: carry the validated scanning offset across partial fragments rather than scanning an unchanged prefix on every token, reducing quadratic long-sentence work; compare one-shot output with character-at-a-time input and count examined positions.
2. heimdall-api/heimdall/voice/chunker.py SentenceChunker.feed: offer a separately configured maximum pending character budget with an explicit incomplete-segment marker for exceptionally long unpunctuated streams; test a synthetic long input and distinguish forced segmentation from a normal sentence.
3. heimdall-api/heimdall/voice/chunker.py SentenceChunker._boundary: add an opt-in abbreviation rule for conventional titles followed by whitespace, reducing awkward TTS cuts without changing the existing simple default; test title, decimal and true sentence-ending cases in a fragment partition matrix.
4. heimdall-api/heimdall/voice/chunker.py CLOSERS: support locale-specific closing guillemets and paired punctuation through an explicit punctuation policy instead of a single fixed set; test selected multilingual delimiters with split fragments.
5. heimdall-api/heimdall/voice/chunker.py chunk_text: parameterize a property test over all split positions of short representative text, asserting the same finalized segments for one-shot and fragmented processing; include mixed terminator clusters and closing brackets.
6. heimdall-api/heimdall/voice/chunker.py SentenceChunker.flush: define whether a subsequent feed begins a fresh stream, documenting reset semantics so reuse cannot be confused with continuation; test two independent input streams separated by flush.
7. heimdall-api/heimdall/voice/chunker.py SentenceChunker.pending: add a read-only pending-length observation for telemetry consumers that do not need to copy or inspect the text; check length after several feeds, emitted sentences and flush.

## 2026-12-28

Default branch `development` at [`26578cd4c192`](https://github.com/hrabanazviking/Heimdall-SL-Hermes-Agent/tree/26578cd4c1923ceed8e45d7f299fc3b1d16c1564); active.

Proposal-only review by Sága | RuneForgeAI Research Skald. Scope: code/static analysis.

1. heimdall-api/heimdall/voice/chunker.py SentenceChunker.feed: reject a non-string fragment before touching the buffered valid text rather than a concatenation exception; test None, bytes, an integer and an ordinary string with pending text.
2. heimdall-api/heimdall/voice/chunker.py SentenceChunker._boundary: document and independently test whether nonbreaking spaces and Unicode decimal digits should satisfy the existing isspace/isdigit rules, so multilingual speech boundaries remain predictable; include a narrow no-break space and Arabic-Indic digits.
3. heimdall-api/heimdall/voice/chunker.py SentenceChunker.feed: distinguish transport end-of-stream from a cancelled stream by adding a discard/reset method that does not emit pending speech; test interruption after an incomplete sentence and that the next turn starts clean.

Limitations: Exact chunker available; alternate offers path not retrieved. No tests run.

## 2026-12-29

Default branch `development` at [`c39393765591`](https://github.com/hrabanazviking/Heimdall-SL-Hermes-Agent/tree/c3939376559113bb07ca499413348f31cec02af5); active.

Proposal-only review by Sága | RuneForgeAI Research Skald. Scope: Code: heimdall-api/heimdall/awareness/places.py; cumulative proposals checked.

1. places.py parse_slurl: reject nonfinite coordinates before building a destination, preserving meaningful map position; test finite coordinates and NaN/Infinity text.
2. places.py parse_slurl: handle URL parsing ValueError as a malformed input result, rather than escaping the advertised None contract; test an invalid bracketed host and valid map URL.
3. places.py destination_from_payload: reject Boolean coordinate values rather than converting True into a measured position; test a Boolean and zero coordinate.
4. places.py destination_from_payload: require region identity to be a nonblank string, avoiding accidental names formed by serializing a nested object; test whitespace, object and real names.
5. places.py record_region: validate all supplied numeric fields before updating an existing entry, so a bad second field cannot leave the first updated; test one valid and one malformed coordinate and compare prior state.
6. places.py record_region: detach nested payload values at ingestion, preventing later caller mutation from modifying stored region evidence; simulate a nested list edit after record.
7. places.py confirm_teleport: copy confirmed destination into a historical value and provide detached query results, preserving arrival evidence; modify the original and the returned history entry in a fixture.
8. places.py confirm_home_set: store a detached destination so later edits cannot silently change the home location; mutate the original and inspect home command parameters.
9. places.py _payload_timestamp: require timezone-aware ISO timestamps, distinguishing an invalid local timestamp from accepted absolute time; test equal instants with distinct offsets.
10. places.py _recent_search_times: use a monotonic pacing clock separate from event timestamps to keep rolling search limits robust to clock adjustment; test a wall-clock rewind with monotonically advancing elapsed time.

Limitations: Static source review only; no tests executed or code changed.


## 2026-12-30

Default branch `development` at [`247fe3cee2ad`](https://github.com/hrabanazviking/Heimdall-SL-Hermes-Agent/tree/247fe3cee2ad22ed621ce8ecdaa5f26bd4e5eb6e); public, active.

Proposal-only review by Sága | RuneForgeAI Research Skald. Scope: Pinned static review: heimdall-api/heimdall/chat/channels.py, heimdall-api/heimdall/chat/debt.py, heimdall-api/heimdall/core/governor.py; cumulative SAGA_IDEAS.md reviewed.

1. **heimdall-api/heimdall/core/governor.py MessageGovernor._roll_day** — Use explicit monotonically nondecreasing accounting day and distinguish clock anomaly from rollover.
   - Payoff: A backward wall-clock jump cannot silently reset the daily counter.
   - Check: Inject forward midnight then backwards timestamp and confirm the count does not rewind.
2. **heimdall-api/heimdall/core/governor.py MessageGovernor.check/record_sent** — Add an atomic admission reservation released on unsuccessful send, alongside the confirmed counter.
   - Payoff: Concurrent queued messages cannot oversubscribe the operator cap while awaiting receipts.
   - Check: Two synthetic requests at the last available slot, one success and one denied.
3. **heimdall-api/heimdall/core/governor.py MessageGovernor** — Expose typed read-only accounting status with remaining quota and confirmed versus reserved counts.
   - Payoff: Operator dashboard shows useful limits without interpreting internal mutable state.
   - Check: Verify an empty, full and pending reservation snapshot.
4. **heimdall-api/heimdall/core/governor.py MessageGovernor.cap** — Validate cap at construction against the declared operator maximum and integer domain.
   - Payoff: Misconfiguration fails before outbound service starts.
   - Check: Table-test negative, Boolean, over-limit and ordinary lower settings.
5. **heimdall-api/heimdall/core/governor.py MessageGovernor.record_sent** — Bind accounting receipt to its admitted command identity and make duplicate receipt no-op.
   - Payoff: Repeated completion notifications cannot inflate usage counts.
   - Check: Replay identical synthetic receipt then a distinct confirmed message.
6. **heimdall-api/heimdall/chat/channels.py KnownAvatars.learn** — Introduce explicit collision outcome for a display-name reassignment instead of only returning True.
   - Payoff: Caller can distinguish an ordinary observation from invalidated identity edges.
   - Check: Observe two UUIDs carrying the same name and inspect the typed outcome.
7. **heimdall-api/heimdall/chat/channels.py KnownAvatars.__contains__** — Handle unhashable object input consistently with the public membership contract.
   - Payoff: Consumer can probe uncertain metadata without an incidental TypeError.
   - Check: Check list, mapping, None, string and known identifier.
8. **heimdall-api/heimdall/chat/channels.py KnownAvatars.learn** — Add a pure invariant-checking helper verifying both maps are reciprocal after every observed rename in tests.
   - Payoff: Reduces risk of stale reverse references when bookkeeping evolves.
   - Check: Generate permutations of name reuse and renames with fictional identities.
9. **heimdall-api/heimdall/chat/debt.py matches_settlement** — Require nonempty targeted identity rather than equality of two empty strings.
   - Payoff: Missing recipient evidence cannot be interpreted as a confirmed exact target.
   - Check: Test paired empty identifiers and nonempty matching synthetic identifiers.
10. **heimdall-api/heimdall/chat/debt.py find_settlement_candidate** — Offer an immutable candidate handle containing channel and source record identity for subsequent reconciliation.
   - Payoff: The watcher can verify a candidate still exists before settling it after concurrent updates.
   - Check: Simulate candidate removal between selection and settlement without settling a replacement.

Coverage note: Static sample only; no tests executed or source changed.



## 2026-12-31

Default branch `development` at [`30f08b87b34e`](https://github.com/hrabanazviking/Heimdall-SL-Hermes-Agent/tree/30f08b87b34e5df667d5be7f12d398fe0dcd2650); public, active.

Proposal-only review by Sága | RuneForgeAI Research Skald. Scope: bounded pinned-source sample and cumulative idea-ledger comparison. No execution.

1. **heimdall-api/heimdall/awareness/places.py parse_slurl** — Require finite coordinate values before constructing a destination
   - Payoff: Prevents nonsensical waypoints
   - Check: Check NaN, infinity, finite coordinates
2. **heimdall-api/heimdall/awareness/places.py parse_slurl** — Preserve segment positions rather than removing every empty path segment
   - Payoff: Avoids a malformed sparse coordinate being shifted to another axis
   - Check: Compare absent trailing and empty middle slots
3. **heimdall-api/heimdall/awareness/places.py destination_from_payload** — Treat Boolean coordinate inputs as invalid independently of numeric types
   - Payoff: Avoids interpreting flags as positions
   - Check: Fixture true and ordinary zero
4. **heimdall-api/heimdall/awareness/places.py Destination** — Introduce immutable destination snapshots for home/history
   - Payoff: External consumer cannot accidentally change recorded place
   - Check: Return a record and attempt mutation
5. **heimdall-api/heimdall/awareness/places.py _record_result_entry** — Preserve empty supplied summary versus absent summary with explicit field precedence
   - Payoff: Applies stated exactly-as-supplied semantics
   - Check: Test empty summary with nonempty description and both absent
6. **heimdall-api/heimdall/awareness/places.py search_results** — Add bounded page cursor for held results
   - Payoff: Avoids copying indefinite historical result lists during UI queries
   - Check: Fixture multiple pages and stable order
7. **heimdall-api/heimdall/awareness/places.py _validate_search** — Reject non-string query at typed boundary rather than coercing arbitrary objects
   - Payoff: Clear invalid-input feedback
   - Check: Test list, number, whitespace and valid query
8. **heimdall-api/heimdall/awareness/places.py confirm_search** — Distinguish a malformed result container from a confirmed empty search response
   - Payoff: Keeps results audit meaningful
   - Check: Check object versus empty list
9. **heimdall-api/heimdall/awareness/places.py _ingest_search_results** — Associate filed records with an explicit receipt identity to deduplicate retried seam events
   - Payoff: Repeated event delivery does not multiply identical observations
   - Check: Replay synthetic result receipt twice and distinct receipt once
10. **heimdall-api/heimdall/awareness/places.py _recent_search_times** — Separate monotonic pacing from observed event timestamps
   - Payoff: Wall-clock changes need not distort pacing state
   - Check: Inject a clock correction in isolated fixture

Coverage note: 10 qualifying public proposals; bounded sample, no code changes or tests executed.


## 2027-01-01

Default branch `development` at [`ce5591084551`](https://github.com/hrabanazviking/Heimdall-SL-Hermes-Agent/tree/ce55910845514edffdedaeaef40a0609859ec55a); public, active.

Proposal-only review by Sága | RuneForgeAI Research Skald. Scope: bounded pinned-source sample and cumulative idea-ledger comparison. No execution.

1. **heimdall-api/heimdall/core/governor.py _roll_day** — Timezone contract: Require an aware UTC-convertible injected datetime and a typed bad-clock result.
   - Payoff: Keeps daily boundary independent from host timezone.
   - Check: Synthetic UTC, offset-aware and naive timestamps..
2. **heimdall-api/heimdall/core/governor.py record_sent** — Reconciliation audit: Record admission and confirmation days separately in accounting receipts, with explicit policy for delayed delivery.
   - Payoff: Avoids ambiguity in cross-midnight reconciliation.
   - Check: Stub a message dispatched before midnight and confirmed after it; verify both dates..
3. **heimdall-api/heimdall/core/governor.py Decision** — Decision vocabulary: Define a typed reason vocabulary and public render mapping separate from boolean allowance.
   - Payoff: Clients can classify denial without parsing arbitrary strings.
   - Check: Check all current reason codes map to distinct diagnostic names..
4. **heimdall-api/heimdall/core/governor.py engage_kill_switch/release_kill_switch** — Operator control receipt: Add a separate transition receipt recording previous and current state, without logging command contents.
   - Payoff: Makes repeated operator toggles independently auditable.
   - Check: Engage twice then release; distinguish idempotent repeats from transitions..
5. **heimdall-api/heimdall/chat/channels.py KnownAvatars** — Map snapshots: Offer an immutable sorted snapshot for diagnostic display, preserving observed identities without exposing mutable dictionaries.
   - Payoff: Stable debugging and tests.
   - Check: Compare two insertion orders with same synthetic associations..
6. **heimdall-api/heimdall/chat/channels.py KnownAvatars.learn** — Observation age: Attach observation timestamp and reject stale overwrites under an explicit ordering contract.
   - Payoff: Delayed events cannot regress recent name observations.
   - Check: Replay newer then older fixture for same identity..
7. **heimdall-api/heimdall/chat/channels.py Interaction** — Addressing clarity: Document explicit provenance for missing grid timestamp versus available received time in serialized receipts.
   - Payoff: Separates transport observations from origin time.
   - Check: Round-trip missing grid time and numeric zero..
8. **heimdall-api/heimdall/chat/channels.py CLASSIFICATIONS** — Speak classification checks: Add a table regression crossing direct channel and competing inferred labels to freeze precedence.
   - Payoff: Prevents refactoring classification behavior from conflating observed channels.
   - Check: Synthetic direct plus named and group ambient controls..
9. **heimdall-api/heimdall/voice/chunker.py SentenceChunker.feed** — Empty fragment behavior: Add explicit contract for whitespace-only fragment at a boundary versus empty transport fragment.
   - Payoff: Prevents ambiguous premature TTS emission.
   - Check: Compare a terminator followed by empty input and then whitespace..

Coverage note: 9 qualifying public proposals; bounded sample, no code changes or tests executed.
