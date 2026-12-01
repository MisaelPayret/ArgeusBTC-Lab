# DHE Roadmap — Windows / Bitcoin SHA-256d

Status is maintained in `PROGRESS.md`. Each milestone has explicit evidence;
planned work is not described as implemented.
Revision Windows: 2026-11-29. Meta 1 TH/s no demostrada, sin plazo de
descubrimiento. Android y otras monedas quedan fuera del MVP.

## Milestone 0 — Research and plan

- [x] Record initial architecture, acceptance gates, and platform constraints.
- [x] Registrar hardware y magnitud cuantitativa de la meta, sin brecha
  real hasta tener baseline medido.
- [x] Separate confirmed facts from pending research and measurement.
- [ ] Revisit sources, prior art, licenses and distribution before release.

## Milestone 1 — Windows toolchain and safety gate

- [x] Interfaz WPF completa sin motor (fase 1 de UI), con compuertas y modo
  simulado rotulado.
- [ ] Aprovisionar MSVC/CMake y fijar versiones/checksums (.NET SDK 10.0.404
  local ya disponible).
- [ ] Validar sensor CPU, AC y caducidad; no autorizar carga sin ellos.
- [ ] Probar supervisor Job Object, cap CPU, heartbeat y stop <=1 s.
- [ ] Registrar build host y condiciones sin pruebas de carga sostenida aun.

## Milestone 2 — Correct SHA-256d baseline

- [x] Implement portable scalar SHA-256 and SHA-256d in C++.
- [x] Test standard SHA-256 vectors, padding/block boundaries, multi-block
  input, and Bitcoin genesis header serialization/hash.
- [x] Compare against an independent implementation and record byte-order
  conventions.
- [ ] Definir proceso worker/IPC limitado y ledger de rangos no solapados.

## Milestone 3 — Offline benchmark

- [ ] Count actual completed hashes with monotonic elapsed time.
- [ ] Con gates de hito 1, ensayo de 60 s antes de duraciones sostenidas.
- [ ] Show only measured hash rate; omit unmeasured energy/temperature.
- [ ] Comparar baseline escalar y software SHA-256d establecido; guardar
  raw samples/rangos/metadata y brecha real `10^12 / H_s_medido`.

## Milestone 4 — Safety controller

- [ ] WPF minima con inicio/stop/pausa, estado y ultimo benchmark real.
- [ ] Perfiles provisionales: 2/4/6 workers con caps 20/35/50%, no permisos
  automaticos para escalar; elegir por mediciones y respuesta interactiva.
- [ ] Reducir a 70 C, pausa 80 C, reanudar pausa termica bajo 65 C/60 s.
- [ ] Probar sensor ausente/caducado, AC desconectado, suspension/cierre.
- [ ] Sin GPU, autostart, bloqueo de suspension ni tuning privilegiado.

## Milestone 5 — Bitcoin work and Stratum V1

- [x] Serialize and hash the fixed 80-byte header; decode compact target and
  compare with byte-order fixtures (genesis header verified).
- [x] Assemble already-decoded coinbase parts and fold ordered Merkle siblings
  with raw SHA-256d byte fixtures.
- [x] Validate decoded job snapshots against caller-supplied job ID, coinbase,
  extranonce, and Merkle-branch limits; enforce an explicit proof-of-work limit
  and reject a zero share target.
- [x] Parse one bounded UTF-8 `mining.notify` JSON document offline; enforce
  message/depth/field limits and reject duplicate or unexpected fields.
- [x] Parse bounded `mining.set_extranonce` and `mining.set_difficulty`
  notifications without changing their wire values.
- [x] Read newline-delimited frames offline with a fixed, bounded buffer and
  explicit handling of oversized, empty and truncated messages.
- [x] Convert an exact difficulty number to a validated share target using an
  explicit caller-supplied difficulty-one reference.
- [x] Parse bounded `mining.subscribe` responses offline, matching request ID
  and preserving subscriptions and extranonce values.
- [x] Parse bounded `client.show_message` text notifications offline without
  rendering or executing server-provided content.
- [x] Parse bounded `mining.set_version_mask` notifications offline, validating
  the BIP 310 32-bit hexadecimal mask.
- [x] Parse matched `mining.configure` responses for version-rolling status and
  mask without retaining pool-provided text.
- [x] Parse bounded `client.reconnect` suggestions offline without following
  them or authorizing credential forwarding.
- [x] Check bounded non-witness transaction framing and canonical CompactSize
  encodings offline, independently of consensus validation.
- [x] Check the coinbase null outpoint and script length offline.
- [x] Assemble bounded coinbase bytes from a parsed job and negotiated
  extranonces; reject malformed transaction structure before job use.
- [x] Parse matched boolean JSON-RPC responses offline without conflating
  `false` results, pool errors or payment status.
- [x] Validate BIP 34 coinbase height with an explicit nonzero expected height;
  leave activation and chain context to the caller.
- [ ] Parse remaining negotiated messages, check other coinbase rules, and
  integrate transaction checks into job preparation.
- [ ] Integrate framing with a timed, validated TLS connection.
- [x] Enforce a decoded target against an explicit proof-of-work limit.
- [ ] Validate expected `nBits` from chain context and keep network/share
  targets distinct.
- [x] Allocate thread-safe, non-overlapping nonce ranges; stop at exhaustion
  without wrapping.
- [x] Apply BIP 310 version bits to a job version and reject bits outside the
  supplied negotiated mask.
- [ ] Choose a pool only after documenting its minimum difficulty, worker
  credentials, TLS, payout policy, and CPU-miner terms.
- [ ] Implement only the negotiated protocol subset and safe reconnect.
- [ ] Verify a pool-confirmed share; otherwise keep pool support marked
  unverified and do not simulate success.

## Milestone 6 — Accounting and payout verification

- [ ] Add source-tagged pool accounting where the selected pool exposes it.
- [ ] Keep estimates, credited balance, pending withdrawal, and payment
  transaction separate.
- [ ] Verify a payout transaction/output before displaying “paid”.
- [ ] Never store private keys or seed phrases.

## Milestone 7 — Research and release

- [ ] Benchmark midstate, AVX2, SHA x86, and hybrid variants one at a
  time with scalar differential tests.
- [ ] Test sustained performance and recovery on the actual target device.
- [ ] Publish negative results and environmental conditions.
- [ ] Revisar redistribucion/licencias y generar ejecutable Windows firmado
  cuando exista identidad de firma; no afirmar firma antes de verificarla.
- [ ] Entregar laboratorio aunque no alcance la meta; declarar limites.

## Linea abierta — Meta 1 TH/s e innovacion

- [ ] Formular ventaja especifica respecto a kernels optimizados existentes.
- [ ] Comprobar antecedentes, exactitud y cobertura antes de llamar algo nuevo.
- [ ] Evaluar E1-E7 de [RESEARCH_DHE.md](RESEARCH_DHE.md); mantener negativos.
- [ ] Solo afirmar 1 TH/s tras tres ensayos independientes de 60 min dentro
  de seguridad/respuesta, candidatos locales unicos y auditoria independiente.
- [ ] Si no se alcanza, registrar rendimiento y brecha sin elevar limites.

## Historial

- 2026-11-29: ruta Android sustituida por Windows. Las tareas anteriores de
  APK/NDK no se completaron: quedan fuera del alcance elegido, no hechas.
- 2026-11-30: validacion offline de snapshots de jobs Stratum ya decodificados.
  Comprueba limites de job ID, coinbase agregada, extranonces y ramas Merkle,
  target de red contra powLimit explicito y target de share no nulo. Parser,
  controles previos a asignacion, contexto de dificultad y serializacion de
  transacciones siguen pendientes.
- 2026-12-01: framing offline por lineas con buffer acotado y errores
  explicitos; el transporte real, sus timeouts y el resto de mensajes siguen
  pendientes.
- 2026-12-01: parsers offline acotados de `mining.set_extranonce` y
  `mining.set_difficulty`, reutilizando la validacion estricta del envelope.
  Extranonce1 conserva su orden hexadecimal; difficulty retiene el token JSON
  decimal exacto, sin conversion a `double` ni derivar target aun.
- 2026-12-01: conversion offline exacta de difficulty a share target, con
  referencia de dificultad 1 explicita, limites y errores verificables. La
  convencion del pool, su integracion y la red siguen sin validar.
- 2026-12-01: parser offline de respuesta `mining.subscribe`; comprueba ID,
  limite de mensaje, suscripciones, extranonce y error del pool. Sin sesion ni
  compatibilidad validada con un pool real.
- 2026-12-01: validador offline estructural de transacciones sin witness,
  longitudes CompactSize canonicas y limites de bytes, entradas, salidas y
  scripts. No valida consenso ni caracteristicas de coinbase.
- 2026-12-01: controles adicionales offline para coinbase: una entrada con
  outpoint nulo y script de 2 a 100 bytes. Validacion contextual, importes,
  testigo e integracion al job siguen pendientes.
- 2026-12-01: ensamblado acotado de coinbase desde `mining.notify`, extranonce
  negociado y extranonce2 exacto; rechaza estructura no valida antes de
  devolver bytes. Parser booleano de respuestas emparejadas por ID mantiene
  `false` separado de errores del pool. Sin sesion, conexion o pagos.

