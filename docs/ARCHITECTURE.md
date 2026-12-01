# DHE Architecture — Windows x64

Revision: 2026-12-01. Arquitectura vigente para esta notebook. Existe una
referencia portable C++17 de SHA-256/SHA-256d con vectores conocidos y busqueda
de nonce acotada, ademas de un worker WPF de heartbeat para validar supervision.
Aun no hay worker de hashing ni mineria. Bitcoin SHA-256d exclusivamente;
1 TH/s es una meta abierta, no una propiedad de esta arquitectura.

## Module boundaries

| Module | Responsibility | Must not own |
|---|---|---|
| `desktop/ui` | WPF/C#, consentimiento, estado y stop visible | Hash loops, pool truth, thermal policy |
| `desktop/controller` | Workers, duty cycle, Job Object y pausas | Forzar voltaje/frecuencia, mineria oculta |
| `desktop/monitoring` | CPU sensor validado, frescura, AC y suspension | Inventar temperaturas o potencia |
| `desktop/pool` | TLS, Bitcoin V1, jobs inmutables y respuestas | Ejecutar instrucciones remotas |
| `desktop/data` | SQLite, fuente y momento de observaciones | Tratar estimaciones como pagos |
| `native` | C++17, SHA-256d, target, nonce y cancellation | UI, credenciales, red, sensores |
| `tests` | CTest, known answers, diferencial y lifecycle Windows | Fabricar evidencia de pool/temperatura |

La UI/controlador supervisa un proceso worker dentro de un Windows Job Object,
con limite CPU y kill-on-job-close. Sin permisos de escape a procesos hijos.
El IPC implementado es solo un heartbeat por named pipe local `CurrentUserOnly`
con frame fijo y secuencia estricta; un frame invalido, EOF o timeout detiene el
Job Object. The native API now defines a bounded in-process job/result contract
with a nonzero generation ID, immutable header snapshot, assigned nonce range,
target and at most 4096 hashes. Results preserve generation/range identity,
cursor, count, cancellation/exhaustion state and at most one candidate; the
validator checks these invariants and recomputes any candidate against the
snapshot and target. It does not independently prove a no-candidate claim.
This is not yet a serialized IPC protocol: the supervised process still sends
heartbeats only. No shell is used to launch commands.
Keep the native hash library buildable and testable without the UI; the core
returns candidates, never a pool-accepted result.

## Data flow

```text
User Start
  -> validate settings and consent
  -> require AC and validated/fresh CPU sensor before hashing
  -> create supervised worker with CPU cap and cancellation
  -> connect/subscribe/authorize pool (if pool mode is selected)
  -> validate and snapshot work job
  -> allocate disjoint nonce ranges
  -> native SHA-256d candidate search, exact scalar/x86 kernel
  -> compare candidate with share target and block target
  -> submit valid share candidate
  -> match response ID and record accepted/rejected/stale/unknown
  -> persist sourced event and update UI
```

Offline benchmark mode never opens a pool connection. Its output is hash count,
elapsed monotonic time, derived hashes/second, implementation ID, runtime CPU
features, and test/build identifiers. It must not synthesize shares or earnings.

## Native cryptographic core

- `native/` now contains a portable scalar C++17 SHA-256/SHA-256d reference
  using fixed-width unsigned 32-bit words and explicit big-endian byte helpers.
  Build and test it separately from WPF with CMake/CTest; bounded nonce search
  is available but is not connected to the UI or a mining loop.
- Expose one unambiguous digest byte convention and separate Bitcoin's
  serialized header order, integer encoding, and human-facing hash hex.
- SHA-256 accepts arbitrary byte strings and implements padding and 64-bit bit
  length; SHA-256d hashes the first digest bytes exactly as returned.
- `bitcoin_work` now serializes the 80-byte header and hashes it. Previous-hash
  and merkle-root arrays are already in wire order; numeric fields are little
  endian. Compact `nBits` decoding rejects zero, negative and overflowing
  targets, and comparison reverses digest bytes to compare Bitcoin's integer
  value against a big-endian target. Chain-context difficulty and Stratum
  message parsing are handled separately.
- A caller-supplied proof-of-work limit can bound a decoded target.
  `validateJobTemplate` accepts only an already-decoded snapshot and explicit
  size limits; it checks job ID, aggregate coinbase size, extranonces, Merkle
  branch count, the network target against that limit, and rejects a zero share
  target. It does not parse untrusted pool messages, validate share-target
  semantics, or derive expected difficulty from chain context.
  `NonceRangeAllocator` issues thread-safe half-open ranges without wrapping;
  create a fresh allocator per immutable job generation.
  `searchNonceRange` checks each nonce against a nonzero big-endian target,
  observes atomic cancellation, and caps each call at 4096 hashes. It returns
  the next untested nonce and at most one candidate; it does not validate or
  submit shares. `NonceWorkerJob` and `NonceWorkerResult` bind this bounded
  search to a nonzero generation ID and assigned range; the validator checks
  result identity, progress invariants and candidate digest/target. The job
  structs are native in-process types, not a wire format, and are not connected
  to the supervised worker or benchmark.
- Coinbase helpers concatenate already-decoded pieces and fold raw digest
  siblings in order. The caller must provide non-witness transaction bytes for
  a txid; transaction parsing and witness stripping are not implemented.

  The native `applyVersionRolling` helper follows BIP 310's
  `(job_version & ~last_mask) | (version_bits & last_mask)` rule and rejects
  version bits outside the supplied mask rather than silently clearing them.
  The caller must supply the latest mask from a successfully negotiated
  version-rolling extension; the helper does not track connection/job state or
  construct `mining.submit`.

- The 80-byte Bitcoin header spans two first-hash compression blocks. A
  midstate optimization may cache compression of the fixed first 64 bytes only
  when those exact 64 bytes are unchanged. nTime (bytes 68-71) can change
  without invalidating that prefix. The second SHA-256 still hashes the
  32-byte first digest.
- SIMD AVX2 / SHA x86 kernels are optional dispatch targets. Runtime
  detection and known-answer validation precede selection; the scalar path is
  always available.
- No NEON/ARM kernel in the Windows MVP. Runtime CPUID and OS vector support
  must both be checked; capability does not imply throughput.
- Select one verified backend per worker; different non-overlapping ranges
  may run on workers concurrently. "Dual" does not mean counting the same
  nonce twice or an automatic doubling of useful throughput.

## Bitcoin work model

Pool job data is not itself an 80-byte header. The adapter must assemble the
coinbase from the pool-supplied prefix, extranonce1, miner extranonce2, and
suffix; hash it; fold each merkle branch in the specified order; and serialize
version, previous hash, merkle root, time, compact bits, and nonce correctly.
All conversions are covered by byte-for-byte fixtures before work is enabled.

`Core.Pool.StratumNotifyParser` currently parses one UTF-8 JSON document for
`mining.notify` only. It checks the byte limit before `JsonDocument` parsing,
limits JSON depth, rejects duplicate/unexpected envelope fields, and bounds
job ID, coinbase parts, and Merkle branches. It preserves protocol hex text
without byte-order conversion. Invalid UTF-8 or Unicode encountered while
reading JSON strings is reported as invalid JSON. This parser is not connected
to a socket and does not itself parse difficulty/extranonce messages.

`Core.Pool.StratumLineReader` reads LF- or CRLF-terminated byte messages from
a caller-owned `Stream`, preserving fragmented UTF-8 until parsing. It
allocates a fixed `maxMessageBytes + 2` byte buffer, with 64 KiB by default
and a configurable maximum of 1 MiB; the limit excludes the line terminator.
An oversized, empty, or incomplete frame terminates the reader. Stream errors
and cancellation during I/O are propagated and also prevent reader reuse;
concurrent reads are rejected. The caller must handle the result, close the
connection after errors, and enforce read deadlines. A custom frame limit
should match the parser's `MaxMessageBytes`. No socket integration exists yet.

`Core.Pool.StratumSetExtranonceParser` validates the bounded
`mining.set_extranonce` envelope, even-length hex extranonce1 and integer
extranonce2 size. `Core.Pool.StratumSetDifficultyParser` accepts only positive
JSON numbers and retains their exact token so a later target conversion does
not start from a rounded `double`. Neither parser changes session/job state.

`Core.Pool.StratumShareTargetCalculator` separately calculates
`floor(difficultyOneTarget / difficulty)` using integer arithmetic, with the
exact JSON decimal and exponent. The caller must supply a nonzero 32-byte
unsigned big-endian difficulty-one reference; there is no default pool
convention. Results are unsigned big-endian, left-padded to 32 bytes like the
native `Target256`, and errors are returned for malformed/nonpositive numbers,
tokens over 128 characters, exponent magnitudes over 512, zero targets or
targets above 256 bits. No pool adapter or native interop is connected.

[Bitcoin Wiki](https://en.bitcoin.it/wiki/Difficulty#How_is_difficulty_calculated.3F_What_is_the_difference_between_bdiff_and_pdiff.3F)
documents distinct block- and pool-difficulty-one conventions; a selected
pool's reference and rounding must be verified before use. Stratum V1's
[`mining.set_difficulty`](https://en.bitcoin.it/wiki/Stratum_mining_protocol#mining.set_difficulty)
applies to the next job, but this calculator does not manage job state.
The [JSON number grammar](https://www.rfc-editor.org/rfc/rfc8259#section-6)
and .NET 10's unsigned big-endian
[`BigInteger` constructor](https://learn.microsoft.com/en-us/dotnet/api/system.numerics.biginteger.-ctor?view=net-10.0)
and [`ToByteArray`](https://learn.microsoft.com/en-us/dotnet/api/system.numerics.biginteger.tobytearray?view=net-10.0)
define the parsing and encoding boundaries.

`Core.Pool.StratumSubscribeResponseParser` parses an offline V1 subscribe
response only when its nonnegative integer ID matches the caller's pending
request. It bounds the JSON message/depth, subscription entries and text,
and both extranonce sizes. Valid pool errors are reported separately with
their numeric code, never as success; server error text is not retained.
The parser does not send requests, manage pending IDs or change session state.
The supported response shape follows the
[`mining.subscribe` description](https://en.bitcoin.it/wiki/Stratum_mining_protocol#mining.subscribe);
individual pool compatibility remains unverified.

`Core.Pool.StratumBooleanResponseParser` checks the same bounded JSON-RPC
response envelope, matched nonnegative request ID and boolean result used by
methods such as authorize and submit. A `false` result remains a valid `false`
response; a pool error is a separate outcome with its numeric code only, and
the caller must associate the ID with its request before assigning meaning.
This parser does not imply accepted shares or payments.

`Core.Pool.StratumShowMessageParser` accepts a bounded
`client.show_message` notification and returns its single string parameter as
plain data. It limits JSON bytes, depth, and text length, rejects malformed or
unexpected fields and invalid string encoding, and neither renders nor
executes server-provided content. It is not connected to the UI or a socket.

`Core.Pool.StratumSetVersionMaskParser` parses the `mining.set_version_mask`
notification's eight-hex-digit `TMask` into an unsigned 32-bit value, following
[BIP 310](https://bips.dev/310/) (Draft, Informational). BIP 310 permits this
notification only after successful version-rolling negotiation and says its
mask applies immediately. This parser validates message shape only; it does
not track negotiation state, update an active mask, or change submitted header
versions.

`Core.Pool.StratumConfigureResponseParser` matches a `mining.configure`
response ID and extracts only the version-rolling result. It distinguishes
enabled, rejected, and extension-error outcomes; when enabled, it requires and
validates the negotiated `TMask`. Other extension results are discarded,
duplicate map keys are rejected, and pool errors retain only their numeric
code. Per BIP 310, the caller must send this negotiation before accepting
`mining.set_version_mask`; neither parser manages connection state.

`Core.Pool.StratumReconnectParser` parses the legacy `client.reconnect`
suggestion described by the
[Bitcoin Wiki Stratum V1 reference](https://en.bitcoin.it/wiki/Stratum_mining_protocol)
(which notes that Stratum V1 has no formal BIP specification). It bounds host
text, port, and optional wait time (default maximum one hour; configurable up
to 24 hours), and rejects control characters and URL-like host delimiters.
The result is untrusted data only; the parser never redirects or reconnects.
Any future connection layer must apply the destination policy in
[SECURITY.md](SECURITY.md), must not send credentials to an unapproved host,
and must not silently downgrade TLS.

`Core.Pool.StratumCoinbaseBuilder` inserts the negotiated extranonce1 and an
extranonce2 of exactly the announced byte length between the parsed notify's
prefix and suffix. It checks hex inputs and total size before decoding, then
requires the assembled bytes to pass the offline non-witness coinbase
structure check. It returns no bytes when validation fails. It does not derive
the txid/Merkle root, validate all coinbase consensus rules, mutate job state,
or open a connection.
`BuildWithBip34Height` additionally runs the explicit-height check when the
caller knows BIP 34 applies; the existing `Build` path retains its previous
behavior. Neither method determines activation or constructs a complete job.

The offline native core can concatenate already-decoded coinbase parts and
fold ordered siblings as `SHA256d(current || sibling)`. Inputs and outputs are
raw digest bytes, not display-order hex; the coinbase txid is the SHA-256d of
the **non-witness** transaction serialization, not the wtxid. These helpers do
not parse transactions or pool messages, or remove SegWit witness data. The
snapshot validator checks decoded field sizes only; transaction validation,
network integration of framing, and limits on all other transport buffers
remain requirements for the future pool adapter.

`Core.Bitcoin.BitcoinTransactionSerialization` checks non-witness transaction
framing offline: fixed fields, nonzero input/output counts, canonical
CompactSize values, complete scripts, lock time and no trailing bytes.
Defaults limit the transaction to 4,000,000 bytes, scripts to 10,000 bytes and
each input/output count to 100,000; these are local resource policies, not a
claim of consensus validity. Witness serialization is not accepted or stripped.
The generic validator does not interpret scripts, amounts or previous outputs.
`ValidateCoinbase` additionally requires exactly one input, a zero hash with
index `0xffffffff`, and a 2-to-100-byte coinbase script, as checked by
[Bitcoin Core](https://github.com/bitcoin/bitcoin/blob/master/src/consensus/tx_check.cpp).
`ValidateCoinbaseHeight` optionally checks the BIP 34 height item against an
explicit nonzero expected height. It handles the `OP_1..OP_16` encoding for
heights 1-16 and minimally encoded little-endian script numbers above 16, per
[BIP 34](https://github.com/bitcoin/bips/blob/master/bip-0034.mediawiki).
The caller must know that BIP 34 is active for the selected chain and height;
the function does not determine activation or validate outputs, witness, or
all consensus rules. Neither validator is connected to job preparation. Compare
[Bitcoin's transaction format](https://developer.bitcoin.org/reference/transactions.html#raw-transaction-format)
and Bitcoin Core's [CompactSize reader](https://github.com/bitcoin/bitcoin/blob/master/src/serialize.h)
for serialization details.

Parse compact `nBits` into a validated target; reject malformed/overflowing
targets and enforce the configured network proof-of-work limit. Validate the
expected difficulty against chain context. Compare the 256-bit hash with share and
network targets using the correct integer/endian convention. A block-target
hit is separately surfaced
and only treated as found after the required block is submitted and accepted
by the relevant node/pool.

Track the current job generation. `clean_jobs=true` invalidates old work;
false alone does not. Changes in target/extranonce apply to the appropriate
next job, not retroactively to submissions already pending. Negotiated
version/time rolling must respect the server and Bitcoin rules. Partition nonce space
without overlap and detect wraparound; extranonce2 or time/version rolling is
required to continue after exhausting a range.

## Pool state machine

`Disconnected -> Connecting -> Subscribing -> Authorizing -> Ready -> Closing`
with bounded `Backoff` transitions for recoverable transport errors.

- Use monotonically increasing request IDs and a pending-request table with
  timeouts.
- Parse newline-delimited UTF-8 JSON with a maximum line size and nesting/
  message limits; reject malformed or unexpected fields explicitly.
- Current offline slice: newline framing plus `mining.notify`,
  `mining.set_extranonce`, `mining.set_difficulty`, `client.show_message`,
  `client.reconnect`, `mining.set_version_mask`, `mining.configure` responses,
  subscribe responses, and boolean responses are bounded. Socket
  integration/timeouts and version-rolling session state remain unimplemented.
- Never place credentials or full secret-bearing messages in logs.
- Require TLS for supported endpoints; validate certificates with platform
  trust by default. Plain TCP must be an explicit, clearly warned opt-in if
  retained for compatibility.
- Reconnect with capped exponential backoff and jitter; cancel old workers
  before replacing a job or socket.
- Treat pool method names and responses as protocol data, not commands.
- Maintain a documented per-pool matrix for `mining.set_difficulty`,
  `mining.set_extranonce`, `mining.notify`, optional version rolling, and
  submission response semantics. Do not advertise extensions not implemented.

## Domain status model

Do not collapse these into one “earnings” number:

1. `HashCounted`: local work actually completed.
2. `ShareCandidate`: local candidate meets the current share target.
3. `ShareSubmitted`: request sent, response pending.
4. `ShareAccepted` / `ShareRejected` / `ShareStale`: explicit pool response.
5. `PoolCredited`: sourced from the pool's account API/dashboard.
6. `PaymentObserved`: verified transaction and output to the configured public
   address.

The UI shows timestamps and provenance for remote statistics. Missing data is
shown as unavailable, not zero-success.

## Platform lifecycle and safety

Aplicacion voluntaria visible con accion stop; sin servicio oculto ni
autostart. Suspender, desconectar AC, cerrar controlador, perder sensor o
superar limites cancela hashing. No bloquear suspension. No reanudar
automaticamente despues de suspension o reconexion AC.

Control provisional: dos workers y cap CPU 20%; reducir a 70 C, pausar a
80 C, recuperar bajo 65 C durante 60 s solo en una pausa termica y con
consentimiento de sesion aun vigente. Sensor >5 s, invalido o ausente causa
stop; el cap CPU no garantiza temperatura/potencia.
`SafetyGateEvaluator.CanStart` fails closed unless all six required gate IDs
are present exactly once and every supplied gate passes.
Thermal policy thresholds must be nonnegative and strictly ordered below the
90 C pause ceiling; invalid numeric values block startup.
`ThermalSafetyController` models `ReduceWork` at the reduce threshold,
`Pause` at the pause threshold, and thermal recovery only after a continuous
cool hold, returning `ResumeAtReducedWork`. Missing/stale/implausible readings,
invalid policy, or withdrawn consent return `Stop`. This core decision model is
session-scoped and latches `Stop`; it is not yet connected to a worker or proof
of hardware protection.
`WindowsJobObjectSupervisor` configures a one-process Windows Job Object with
a hard CPU cap and kill-on-close; `Stop` terminates all assigned processes.
Its tests start an idle process and verify termination within one second.
`StartInJob` creates a process suspended, assigns it to the Job Object, and
resumes it only after the CPU cap and kill-on-close protections are active.
`WindowsWorkerSession` launches the executable's `--worker-heartbeat` mode under
the Job Object and stops it on heartbeat failure. The heartbeat is not a mining
worker or job protocol. UI thermal-action wiring, a validated load sensor, and
hashing-load validation remain unimplemented; this is not load approval.
`MonitorAcPowerSafetyAsync` independently polls the injected AC provider at a
configured interval no greater than one second, dispatching each synchronous
read away from the caller and imposing a one-second response deadline. It stops
on battery, unknown status, timeout, provider error, or invalid configuration.
A timed-out synchronous read cannot be forcibly canceled; the monitor stops
and does not start another read. Tests use controlled providers to verify
disconnect, unknown status, error reporting, and a blocked read. It is not wired
to the UI or combined with a real thermal producer; real power transitions,
suspension, and shutdown behavior remain to be verified on the target system.
`MonitorThermalSafetyAsync` can guard a supervised session from a shared
`ThermalSafetyState`: any action other than `Continue`,
including `ReduceWork`, stops the process because no safe load-adjustment IPC
exists yet. It does not resume a stopped process and is not wired to the UI or
the display-only sensor; hardware-load approval remains blocked. Invalid guard
configuration also stops the worker and reports the error, and loss of the
heartbeat cancels the thermal monitor. The producer publishes immutable
readings with their original acquisition timestamps into a bounded FIFO queue;
the guard never invokes the producer and evaluates every published sample,
including a brief hot sample followed by a cooler one. Queue overflow is
reported as a safety error and stops the worker. The guard stops when the last
sample expires, including if the producer blocks. The monotonic freshness
deadline cannot be renewed by republishing the same timestamp or by moving the
wall clock backwards. A missing reading or reported sensor exception is
latched and wakes the guard; consent revocation also wakes it. The independent
consent path must not depend on the sensor producer. This preserves samples
that the producer publishes, not readings the sensor itself fails to expose.
Scheduling and process termination can be delayed by Windows; no hard
real-time shutdown deadline is guaranteed. Producer lifecycle, actual sensor
validation, and integration with the startup gate remain pending.

La eleccion de proveedor termico para autorizar carga es pendiente. Existe un
lector de consulta (`CpuTemperatureMonitor`) separado de esa compuerta: usa
HWiNFO si publica un sensor de CPU y, si no, la zona termica ACPI de Windows
(`\Thermal Zone Information(*)\High Precision Temperature` via PDH, sin driver
ni elevacion). ACPI se muestra como "aproximada": la zona la define el
firmware, no es necesariamente el die y se refresca cada ~8 s en pasos de 1 C.
WMI/ACPI no se toman como temperatura CPU para autorizar carga.
GPU apagada por defecto; no se comparte el
presupuesto termico CPU/GPU sin pruebas. Ver [SECURITY.md](SECURITY.md).

## Persistence

Persist user settings and minimal operational history. Keep pool passwords out
of SQLite and ordinary preferences; store only when the user explicitly opts to
remember them, using Windows DPAPI/Credential Manager and avoiding plaintext
logs/backups. Do not store private keys or seed phrases. Database rows for
shares/rewards include status, event time, source, and external pool/reference
identifier where available.

## Historial

- 2026-11-29: sustituye Compose/JNI/Room/servicio Android por WPF, proceso
  supervisado, SQLite y APIs Windows; nucleo criptografico sigue portable.

