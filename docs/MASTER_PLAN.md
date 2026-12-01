# DHE — Plan maestro para Windows

Revision vigente: 2026-11-29. El usuario eligio trasladar el proyecto a esta
PC y mantener Bitcoin SHA-256d. Plan actualizado; no hay motor, ejecutable ni
benchmark implementados. [Prompt.md](Prompt.md) conserva la solicitud Android
original; esta revision sustituye su plataforma y entrega principal.

## Mission

Crear una aplicacion Windows x64 visible, voluntaria y reproducible para
investigar el mayor hashrate Bitcoin sostenible de esta notebook sin exceder
limites de seguridad. Equipo observado: Ryzen 7 7730U, 8 nucleos/16 hilos,
32 GiB instalados y Radeon integrada, sin GPU dedicada detectada.

**Meta aspiracional: 1 TH/s local real = 10^12 candidatos SHA-256d distintos
por segundo. No es una capacidad demostrada ni una promesa de entrega.**
No existe evidencia de una ruta viable para alcanzarla con este equipo y
limites conservadores. La investigacion puede concluir que no se alcanza.
No reemplazar esta meta por RandomX, hashrate alquilado, ASIC externo,
rendimiento agregado de otras maquinas, hashes repetidos o hashrate virtual.

El primer producto entregable es un laboratorio verificable; no queda
condicionado a inventar un descubrimiento ni debe anunciarse como 1 TH/s.
La meta permanece abierta hasta demostrarse o documentarse su incumplimiento.

## Findings and constraints

- Solo hay documentos en el repositorio, no software minero.
- Runtime .NET disponible, sin SDKs listados en la inspeccion anterior; CMake
  y compilador C++ no detectados. Aprovisionar herramientas es una tarea,
  no prueba de imposibilidad tecnica. No se instalaron en esta revision.
- CPUID informa SHA x86; AVX2 disponible al runtime. Confirmar capacidades
  nuevamente al iniciar el programa y conservar fallback escalar.
- No se obtuvo temperatura CPU fiable ni potencia al enchufe. Resolver
  sensores es un gate previo a cualquier benchmark de carga sostenida.
- TDP de fabricante no equivale a consumo medido ni limite termico seguro.
- A 1 TH/s y 15 W hipoteticos se necesitarian 15 J/TH, equivalentes a
  15 pJ/candidato. No es una medicion ni un limite fisico demostrado.
- De 100 MH/s hipoteticos a 1 TH/s hay 10.000x; desde 1 GH/s, 1.000x.
  Ninguno de esos puntos de partida es un benchmark de esta notebook.
- Bitcoin Core's block-template RPC describes node mining work; Stratum V1 is a
  separate, pool-specific protocol family. There is no selected pool or verified
  low-difficulty service yet. No pool connection, accepted share, reward, or
  payment can be claimed until independently observed.
- Midstate, SIMD y SHA x86 son antecedentes, no inventos nuevos. No hay
  atajo SHA-256d demostrado aqui que prediga nonces ganadores.
- [DESKTOP_FEASIBILITY.md](DESKTOP_FEASIBILITY.md) conserva la evaluacion
  economica anterior: hasta 1 TH/s hipotetico seria unos US$0,84/30 dias brutos
  con su snapshot, sin comisiones ni electricidad. No prometer rentabilidad.

## Product scope for the first usable increment

1. Proyecto Windows reproducible y ejecutable x64 instalable o portable.
2. Portable, independently testable SHA-256 and SHA-256d in native C++.
3. A real offline hash benchmark with measured counts and elapsed time.
4. Control visible de inicio/pausa/stop, Job Object, limites CPU y termicos.
5. Stratum V1 integration only after the byte layout, endianness, job parsing,
   difficulty handling, and submission path are tested.
6. Transparent pool accounting, with estimated, accepted, credited, and paid
   amounts kept distinct.
7. Laboratorio offline primero; declarar mineria de pool solo tras un job real
   y share confirmada externamente. Nada simulado se presenta como aceptado.

Out of scope for the first increment: a wallet, private keys/seed phrases,
guaranteed profitability, automatic reboot mining, privileged tuning, remote
executable code, and claims of beating ASICs. GPU integrada apagada por
defecto; experimentos GPU solo tras evaluar seguridad y eficiencia.

## Architecture

```text
WPF / C# UI (Windows x64)
  └── controller (explicit start/pause/stop; state and policy)
       ├── Windows monitoring (validated CPU sensor, AC, suspend, freshness)
       ├── persistence (SQLite; source and observation time)
       ├── pool transport (TLS/TCP, bounded JSON-lines parser, Stratum V1)
       └── supervised worker process / Windows Job Object
            └── portable native C++ core
                 ├── SHA-256 and SHA-256d reference implementation
                 ├── Bitcoin header/work serialization and target checks
                 ├── nonce-range workers and cancellation
                 └── benchmark variants, enabled only after correctness
```

Mantener hashing independiente de Windows y de la UI. C# coordina sensores,
lifecycle, red, configuracion y presentacion; C++ posee hashing y rangos de
trabajo. Un protocolo IPC local limitado permite abortar el proceso minero
si falla el controlador. No crear un framework generico de plugins.

Estructura propuesta: `desktop/` (UI, controller, monitoring, pool, data),
`native/` (crypto, mining, optimization), `tests/` y `docs/`.
Ver detalles en [ARCHITECTURE.md](ARCHITECTURE.md).

## Staged delivery

| Stage | Deliverable | Acceptance evidence |
|---|---|---|
| 0. Plan and research | This plan and supporting documents | Constraints, risks, sources, and gates are explicit |
| 1. Build foundation and sensors | MSVC/CMake, .NET SDK; validar sensor y supervisor | Build host; falla segura de telemetria/cancelacion |
| 2. Hash core | SHA-256/SHA-256d native library | Implemented and verified: NIST, boundary, multi-block, and Bitcoin genesis vectors pass; no mining loop |
| 3. Benchmark | Offline repeatable benchmark | Measured hash count/time; no fabricated power or temperature |
| 4. Windows laboratory | UI minima, perfiles y kernels verificados | Stop <=1 s; limites y sesiones con AC/sensores validos |
| 5. Work processing | Header serialization, target, extranonce and stale-job rules | Differential tests against independent reference data |
| 6. Pool transport | Stratum V1 subset, TLS, reconnect, submissions | A named pool confirms real accepted shares |
| 7. Accounting | Pool API/statistics and payment verification | Each status maps to a source and is not conflated |
| 8. Device/release | Repeated sustained trials and Windows executable | Mediciones reproducibles; revision de claims y distribucion |

El controlador minimo es requisito del benchmark de etapa 3, no una
proteccion que se agrega despues. Investigacion continua tras baseline y
mantiene gates de exactitud. Plazos orientativos, no garantia: 1-3 dias para
toolchain/sensores, 2-5 para nucleo/tests, 2-5 para benchmark/control, 3-7
para UI/pool y 2-5 para validacion; descubrimiento cientifico sin plazo.

Stages 1–3 are the first engineering milestone. Pool acceptance, target-device
thermal behavior, and payment verification depend on external equipment and
services and must remain marked pending until exercised.

## Dependencies and interfaces

- C++17, MSVC Build Tools, CMake y CTest para hashing y pruebas host.
- C#/.NET SDK LTS soportado y WPF para Windows. Fijar versiones concretas y
  checksums al preparar la primera build; no hay versiones probadas aun.
- API Windows para Job Object, AC/suspension y credenciales DPAPI/Credential
  Manager; SQLite cuando exista historial que persistir.
- Proveedor CPU termico identificado, compatible, con licencia/permisos
  revisados. No asumir que WMI ofrece temperatura CPU ni instalar drivers
  dudosos para obtenerla.
- A documented Stratum V1 subset agreed with the chosen pool; protocol
  extensions and TLS endpoint behavior are pool-specific.
- No production pool endpoint or credentials are selected by this plan.

## Correctness and safety invariants

- SHA-256d means `SHA256(SHA256(serialized_bytes))`; byte order at the Bitcoin
  header, digest display, and target comparison boundaries is explicit and
  tested.
- A candidate hash, locally valid share, pool-accepted share, pool-credited
  earnings, and on-chain payment are different states.
- Target, extranonce y version negociados pertenecen al snapshot del job.
  `clean_jobs=true` invalida trabajo antiguo; false no lo invalida por si solo.
  Rangos no se superponen. Cambiar solo nTime no invalida el midstate de los
  primeros 64 bytes; cachear por bytes exactos.
- Pool messages are length-bounded, validated, and parsed as data. No message
  can execute code or change local safety settings.
- Mineria apagada por defecto. Pausa al desconectar AC, suspender, perder
  controlador o sensores. Sin telemetria CPU valida no se autoriza carga.
- Perfil inicial candidato: dos workers, cap CPU global 20%; reducir a 70 C,
  pausa a 80 C, reanudar bajo 65 C durante 60 s solo tras pausa termica.
  Estos valores son provisionales y deben validarse con OEM/sensor.
  Caducidad >5 s causa stop. Ver [SECURITY.md](SECURITY.md).
- No cambiar voltaje/frecuencia/MSR, ni desactivar antivirus/protecciones.
  No evitar suspension ni reiniciar mineria silenciosamente.
- A benchmark may report hashes/second from actual completed work only. Power
  and joules/hash are omitted unless directly measured by a traceable source.

## Initial risk register

| Risk | Impact | Mitigation |
|---|---|---|
| Toolchain Windows ausente | No executable or native tests yet | Aprovisionar y verificar versiones; no fabricar build |
| Meta 1 TH/s sin evidencia | Puede no alcanzarse ni existir ruta viable | Medir baseline y mejoras; declarar brecha, nunca fabricar logro |
| CPU no competitiva economicamente | No practical block reward; pool may reject/ignore tiny work | Sin promesas de ingresos; comprobar dificultad y politica del pool |
| No uniform Stratum V1 specification | Incorrect shares or incompatible pool behavior | Define a pool-specific compatibility matrix; use fixtures and independent serialization tests |
| Thermal telemetry varies by OEM | Carga sin lectura fiable | No ejecutar carga sin sensor validado; falla segura y watchdog |
| SHA x86/AVX2 capabilities vary | Illegal instruction or misleading performance | Runtime feature detection, portable fallback, and known-answer tests for every selected path |
| CPU mining accelerates battery wear | Hardware/user harm | Clear warning, conservative defaults, bounded profiles, immediate stop, no charger-only assumption |
| Pool accounting is not a payment proof | Misleading earnings display | Identify each data source and verify actual payouts through pool records/on-chain data |

## Completion gates

The app is not a “real pool miner” until it has received a real job, generated
work from the correct job fields, submitted a share, and received the pool's
success response. It is not a “paid miner” until a payment is independently
verified on-chain. No unavailable external gate may be replaced by mock success.

Los criterios criptograficos, protocolos, consentimiento y veracidad del
prompt se conservan. APK/Compose/NDK se sustituyen por ejecutable Windows,
WPF y toolchain host. [ROADMAP.md](ROADMAP.md) y
[BENCHMARK_PLAN.md](BENCHMARK_PLAN.md) definen los gates vigentes.

Una afirmacion de 1 TH/s necesita tres ensayos independientes de 60 minutos,
promedio de candidatos unicos validos >=10^12 H/s en cada uno, dentro de
limites termicos/CPU, sin repetir rangos, y verificacion independiente.
Esto no esta cumplido ni forma parte del MVP terminado. Si hay un metodo de
busqueda sin hashing completo, informar trabajo verificado y probabilidad
por separado: no renombrar candidatos omitidos como hashes calculados.

"Mas optimizado del mundo" exige comparacion amplia e independiente; usar
"mejor variante entre las medidas" con las condiciones publicadas.

## Research references

- [Windows Job Object CPU rate control](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_cpu_rate_control_information)
- [Limitacion de WMI TemperatureProbe](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-temperatureprobe)
- [Bitcoin Core `getblocktemplate` RPC](https://bitcoincore.org/en/doc/25.0.0/rpc/mining/getblocktemplate/)
- [Bitcoin Stratum V1](https://en.bitcoin.it/wiki/Stratum_mining_protocol)
- [NIST FIPS 180-4, Secure Hash Standard](https://nvlpubs.nist.gov/nistpubs/FIPS/NIST.FIPS.180-4.pdf)
- [Antecedentes cpuminer](https://github.com/pooler/cpuminer)
- [Antecedentes cpuminer-opt](https://github.com/JayDDee/cpuminer-opt)
- [AsicBoost, propuesta publicada en 2016](https://arxiv.org/abs/1604.00575)

## Historial

- 2026-11-29, revision Windows: sustituye plataforma Android por eleccion del
  usuario; conserva Bitcoin real y convierte 1 TH/s en meta cientifica abierta.
  Corrige referencia Stratum y cache de nTime. La evaluacion anterior permanece
  historica en [DESKTOP_FEASIBILITY.md](DESKTOP_FEASIBILITY.md).

