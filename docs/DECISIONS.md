# DHE Technical Decision Records

These records capture decisions for the initial project baseline. Revisit them
when the stated evidence or constraints change.

Revision vigente Windows: ver DHE-009 a DHE-013. Los registros anteriores se
conservan; referencias Android son historicas y no obligaciones del MVP.

## DHE-001 — No claims before measurement

**Status:** Accepted  
**Date:** 2026-11-29

**Context:** The product must distinguish locally computed work from pool and
payment facts. Unverified hashrates, accepted shares, rewards, and device
measurements would misrepresent functionality.

**Decision:** Display those values only when measured or sourced. No
simulated-success mode is part of the production app.

**Alternatives considered:** Use sample/demo values in the production
dashboard; rejected because users could mistake them for real mining results.

**Consequences:** Some screens remain empty or unavailable until a real engine,
pool, or payment source exists. Each remote value needs provenance and an
observation time.

## DHE-002 — Portable scalar hash first

**Status:** Accepted  
**Date:** 2026-11-29

**Context:** Optimized kernels can be faster while silently producing wrong
hashes or skipping valid candidates.

**Decision:** Establish a portable C++ scalar SHA-256d reference and known-answer
tests before adding midstate, SIMD, ARM crypto instructions, or scheduling
experiments.

**Alternatives considered:** Start with hand-optimized assembly or a hybrid
kernel; rejected until there is a trusted comparison baseline.

**Consequences:** Initial throughput may be lower. The reference path remains
available for differential tests and as a runtime fallback.

## DHE-003 — Runtime CPU feature dispatch

**Status:** Accepted  
**Date:** 2026-11-29

**Context:** Regional/OEM hardware, OS capability reporting, and instruction
extensions can differ even for devices sharing a marketing name or ARM64 ABI.

**Decision:** Select optional kernels only after runtime feature detection and
retain a scalar fallback. Device model or compile-time target alone is not
evidence that an instruction is safe to execute.

**Alternatives considered:** Dispatch only by model name or compile-time ABI;
rejected because these do not prove runtime instruction availability.

**Consequences:** Optimized code requires guarded compilation, feature checks,
and per-kernel correctness tests. The exact feature API and compiler flags
remain pending the NDK toolchain.

## DHE-004 — Explicit, visible mining

**Status:** Accepted  
**Date:** 2026-11-29

**Context:** Continuous CPU work affects battery, heat, device responsiveness,
and user privacy.

**Decision:** Mining is off by default, starts only after explicit consent, has
a visible ongoing stop control, and never auto-starts after reboot.

**Alternatives considered:** Background or reboot-triggered mining; rejected
because it weakens user control and conflicts with the product's safety
requirements.

**Consequences:** The app may stop when Android/OEM lifecycle restrictions
require it. A foreground-service type must be valid for the use case and is not
a policy exemption.

## DHE-005 — Google Play is not a distribution target for on-device mining

**Status:** Accepted; recheck before release  
**Date:** 2026-11-29

**Context:** The current published Google Play policy says apps may not mine
cryptocurrency on devices, while remote mining management is treated
differently.

**Decision:** Do not target Play Store distribution for the requested
on-device mining behavior while that policy remains in effect.

**Alternatives considered:** Publish the same on-device miner through Play;
rejected as incompatible with the published rule.

**Consequences:** Any other distribution channel requires separate legal,
platform, and user-consent review. Sideloading is not presented as policy
approval or as a guarantee of lawful distribution.

## DHE-006 — Stratum V1 implementation is pool-specific

**Status:** Accepted; pool not selected  
**Date:** 2026-11-29

**Context:** Stratum V1 implementations and extensions differ, and an external
pool's acceptance requirements cannot be inferred from the protocol name.

**Decision:** Define and test an explicit pool compatibility subset. Do not
choose a default pool without verifying its TLS behavior, terms, minimum
difficulty, payout rules, and CPU-miner policy.

**Alternatives considered:** Claim generic V1 support or silently configure an
example pool; rejected because neither demonstrates a real accepted share.

**Consequences:** A pool-confirmed share remains a release gate. Until a pool is
selected and tested, the app must not claim external mining support.

## DHE-007 — Thermal signals are not temperatures

**Status:** Accepted  
**Date:** 2026-11-29

**Context:** Public Android APIs expose thermal status/headroom, but do not
guarantee a CPU temperature reading across devices.

**Decision:** Use thermal status/headroom for control policy and label a
reported battery temperature only as battery temperature. Unknown thermal
state invokes conservative behavior.

**Alternatives considered:** Display thermal status as degrees or infer CPU
temperature from battery readings; rejected as unsupported.

**Consequences:** Some devices cannot show a temperature value. Device testing
is needed to validate controller behavior.

## DHE-008 — Keep signing secrets and build outputs out of source

**Status:** Accepted  
**Date:** 2026-11-29

**Context:** A signing key grants release identity; generated APKs are
reproducible outputs rather than source.

**Decision:** Keep signing credentials outside the repository. Decide APK
publication and artifact handling with the release channel.

**Alternatives considered:** Commit signing material or routine build outputs;
rejected to protect release identity and keep source history clean.

**Consequences:** Release instructions must explain secure signing-key
provisioning without storing secrets in the repository.

## DHE-009 — Windows como plataforma principal, Bitcoin local

**Status:** Accepted; replaces Android delivery/platform assumptions
**Date:** 2026-11-29

**Context:** El usuario eligio esta PC, meta 1 TH/s y no sobreexigir hardware.

**Decision:** Windows x64, C++17/CMake y WPF/C#; supervisor Job Object,
credenciales Windows y SQLite. Bitcoin SHA-256d local, no RandomX ni remoto.

**Alternatives considered:** Continuar APK Android, minar otra moneda o
contabilizar ASIC externo; no corresponden al objetivo elegido.

**Consequences:** Android queda fuera del MVP, no completado. La fuente
original se conserva; herramientas Windows y sensor son pendientes.

## DHE-010 — Meta 1 TH/s no es una capacidad garantizada

**Status:** Accepted as a reporting/correctness constraint
**Date:** 2026-11-29

**Context:** No hay evidencia de una ruta viable a 10^12 H/s con esta notebook.

**Decision:** Conservar meta aspiracional y declarar avance/brecha desde
baseline medido. MVP es laboratorio correcto/seguro, no logro de 1 TH/s.

**Alternatives considered:** Prometer un invento o renombrar trabajo remoto/
omitido como hashes locales; rechazado por falta de evidencia.

**Consequences:** La investigacion puede concluir sin lograr la meta.
Tres ensayos de 60 min bajo limites y auditoria son requisitos del claim.
No declarar "mejor del mundo" por vencer solo a una referencia escalar.

## DHE-011 — Telemetria Windows como gate previo de carga

**Status:** Accepted; replaces unknown-state fallback in DHE-007 for Windows
**Date:** 2026-11-29

**Context:** WMI no proporciona temperatura CPU universal, y la notebook
comparte presupuesto termico CPU/GPU.

**Decision:** Sin sensor CPU validado/fresco y supervisor, no autorizar
hashing de carga. Stop al caducar >5 s, desconectar AC o suspender.
Perfiles/temperaturas son candidatos conservadores hasta validar con OEM.

**Alternatives considered:** Asumir que 20% CPU o TDP de 15 W garantiza
seguridad; rechazado porque no limita directamente temperatura/potencia.

**Consequences:** Puede haber bloqueo real por sensor/licencia/permisos.
No elevar limites ni instalar drivers dudosos para alcanzar la meta.

## DHE-012 — Baseline y antecedentes antes de prometer novedad

**Status:** Accepted
**Date:** 2026-11-29

**Context:** cpuminer/cpuminer-opt y AsicBoost ya investigan optimizaciones.

**Decision:** Referencia escalar para exactitud y referencia optimizada para
rendimiento, ambas reproducibles. Evaluar midstate, AVX2, SHA x86 y batches
separadamente; solo integrar lo que mejore bajo limites iguales.

**Alternatives considered:** Denominar una combinacion nueva "descubrimiento"
o sumar multiplicadores teoricos; rechazado sin demostracion independiente.

**Consequences:** DHE-W es hipotesis, con resultados negativos publicables.
Revisar licencias antes de reutilizar codigo de terceros.

## DHE-013 — Semantica Bitcoin exacta y dependencias de cache

**Status:** Accepted; clarifies DHE-002 and DHE-006
**Date:** 2026-11-29

**Context:** La referencia previa aeternity no especifica Bitcoin; nTime
esta despues del prefijo SHA de 64 bytes.

**Decision:** Usar referencias Bitcoin y fixtures del pool. Nonce 32 bits,
jobs/target inmutables segun negociacion; midstate cacheado por prefijo exacto.

**Alternatives considered:** Aplicar el nonce de 8 bytes de otra blockchain
o invalidar midstate al cambiar solo nTime; descartado como incorrecto/
innecesario para Bitcoin.

**Consequences:** `clean_jobs=false` no invalida jobs antiguos por si solo;
dificultad/extranonce se asocian al siguiente job segun servidor. Probar
rolling y agotamiento de nonce antes de afirmar throughput.

## DHE-014 — Temperatura de consulta separada de seguridad

**Status:** Provisional; no autoriza carga ni distribucion sin revisar licencias
**Date:** 2026-11-30

**Context:** El usuario quiere consultar CPU aun con la sesion detenida. WMI
no expuso temperatura CPU en este equipo; HWiNFO esta instalado, pero requiere
permisos y activacion manual. No se ha comprobado una lectura real.

**Decision:** Leer la memoria compartida de HWiNFO en segundo plano, sin elevar
Argeus, identificar origen/unidad y descartar datos vencidos. Mantener ese
adaptador fuera del proveedor de la compuerta termica.

**Alternatives considered:** Tratar ACPI/GPU como CPU o instalar otro driver
automaticamente; rechazado por falta de identidad o consentimiento.

**Consequences:** HWiNFO debe permanecer abierto y su edicion gratuita limita
la memoria compartida a 12 horas. La lectura no sustituye la validacion OEM,
el supervisor ni la revision de los terminos de interfaz y redistribucion.

## DHE-015 — Respaldo ACPI para la temperatura de consulta

**Status:** Accepted (solo visual)
**Date:** 2026-11-30

**Context:** El usuario prioriza ver siempre una temperatura, aunque llegue con
retraso. El contador PDH `Thermal Zone Information` expone `\_TZ.THRM` en este
equipo sin driver ni elevacion (verificado: 74-77 C en reposo, pasos de 1 C
cada ~8 s). La consulta WMI previa no la habia encontrado.

**Decision:** `CpuTemperatureMonitor` usa HWiNFO si hay lectura de CPU y, si no,
la zona ACPI valida mas caliente, rotulada "Aproximada". PDH por P/Invoke, sin
paquetes nuevos. Sigue fuera de la compuerta termica.

**Alternatives considered:** Driver propio (firma EV/atestacion, riesgo tipo
WinRing0) o PawnIO/LibreHardwareMonitor (lectura Tctl real con admin); quedan
como fases siguientes para un sensor apto para carga.

**Consequences:** Siempre hay un valor visible, pero puede no ser el die ni
reaccionar a picos rapidos. No sirve para autorizar ni limitar carga.

