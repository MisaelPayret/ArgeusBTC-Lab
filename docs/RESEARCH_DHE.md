# DHE Research Notes — Windows / SHA-256d

Status: hypotheses and design directions only. No DHE variant has been
implemented or measured. Revision Windows: 2026-11-29.

## Terminology

“Dual Hash Engine” is the project name for evaluating multiple SHA-256d
implementations and work scheduling. It is not a new hash function, a security
claim, or evidence of improved mining performance. Consensus work continues to
require exact SHA-256d.

Problema: obtener el mayor trabajo Bitcoin util por segundo y joule en esta
notebook bajo limites, investigando una meta local de 1 TH/s. No se supone
que exista un metodo capaz de cumplirla ni que combinar tecnicas sea novedoso.
La UI no debe convertir investigacion pendiente en producto ya logrado.

## Established properties

- Bitcoin proof of work hashes an 80-byte block header twice with SHA-256 and
  interprets the result against a target.
- SHA-256 processes 512-bit blocks and uses 64 rounds over 32-bit words. Its
  padding, message schedule, constants, and initial state are specified by
  NIST FIPS 180-4.
- For a fixed 80-byte header, the first 64 bytes of the first SHA-256 are
  invariant across nonce changes. Their compression state can be cached.
  Cambiar version, previous hash o los bytes relevantes de merkle root puede
  invalidarlo. Cambiar solo nTime (68-71), nBits (72-75) o nonce (76-79)
  no altera ese prefijo; otras precomputaciones del segundo bloque si pueden
  invalidarse. Cachear segun dependencias exactas [R4].
- The second hash is of the 32-byte first digest, so its padding/compression
  pattern is fixed; this is a possible specialization only if it is checked
  against the general implementation for all inputs used.
- Hash outputs are designed to behave unpredictably. No deterministic
  shortcut that skips candidate work based on the previous nonce's digest has
  been established here.

## Experiments

| ID | Hypothesis | Comparison | Correctness gate | Result |
|---|---|---|---|---|
| E0 | Portable scalar baseline is correct | NIST vectors, padding boundaries, Bitcoin genesis header; compared with CPython `hashlib` fixtures | Exact digest bytes on every vector; SHA digest bytes are standard big-endian output, Bitcoin display reverses them | Passed 2026-11-30 |
| E1 | Reusing first-block midstate reduces work per nonce | Scalar full-header SHA-256d vs cached prefix | Exhaustive/random differential test across nonce, time and version changes | Not run |
| E2 | AVX2 multi-lane mejora throughput | Scalar/midstate vs lotes a igual workers/limites | Cada lane igual a referencia; misma cobertura | Not run |
| E3 | SHA x86 interleaved mejora throughput | Kernel runtime-dispatched vs scalar y AVX2 | Known answers y diferencial, sin asumir multiplicadores | Not run |
| E4 | Batch/pipeline scheduling improves sustained throughput | One-stage loop vs separate prepare/hash batches | Identical candidate set; sustained device tests, not only short bursts | Not run |
| E5 | Adaptive worker/duty-cycle policy improves efficiency or comfort | Fixed worker/duty profiles vs controller | Same exact hash workload; device-measured energy only if available | Not run |
| E6 | Early target comparison can safely reject some candidates sooner | Full digest comparison vs mathematically valid staged comparison | Proof plus exhaustive equivalence tests; otherwise do not implement | Not run |
| E7 | Reusar schedule entre versiones permitidas amortiza calculo | Jobs negociados y variantes ordinarias vs reutilizacion | Exactitud/cobertura, legalidad del rolling y costo de preparar jobs | Not run |
| E8 | GPU integrada mejora trabajo/joule neto | CPU sola vs GPU/CPU a igual seguridad | Kernel independiente, calor total, respuesta interactiva | Deferred; GPU off |

## Antecedentes y convergencia

- [R1: cpuminer](https://github.com/pooler/cpuminer) ya contiene hashing Bitcoin
  y kernels optimizados; [R2: cpuminer-opt](https://github.com/JayDDee/cpuminer-opt)
  ofrece antecedentes de optimizacion x86. Comparar algoritmos exactos y
  versiones fijadas; revisar licencias antes de reutilizar/distribuir codigo.
- [R3: AsicBoost (2016)](https://arxiv.org/abs/1604.00575) presenta reutilizacion
  de trabajo y una mejora aproximada del 20% en su contexto de diseno.
  No trasladar ese porcentaje a esta CPU ni llamarlo un invento DHE.
- Midstate elimina una de tres compresiones generales por cabecera: ratio
  ideal de conteo 3/2, no una mejora 10.000x. Los baselines optimizados ya
  pueden usarlo; comparar solo contra scalar seria una victoria trivial.

Se exploraran seis direcciones: (1) cache exacta y especializacion,
(2) AVX2 por lanes, (3) SHA x86 interleaved, (4) schedule entre trabajos
permitidos, (5) controlador/batching adaptativo, (6) GPU integrada.
Converger primero en 1, 2 y 3; integrar 5 solo si supera un loop simple.
4 es experimental dependiente del job; 6 se pospone por presupuesto termico.
No hay afirmacion de prioridad mundial de ninguna combinacion.

Hipotesis de trabajo **DHE-W**: un preparador por snapshot elimina
recomputaciones invariantes y un kernel elegido entre los medidos procesa
rangos disjuntos con lotes dimensionados por cancelacion/eficiencia.
El scheduler puede ahorrar esperas, pero tambien introducir colas/copias.
E4/E5 se rechazan si empeoran la mejor variante simple.

Para llamar nueva a una contribucion: identificar exactamente el cambio,
buscar antecedentes, formular su ventaja respecto al mejor baseline,
publicar prueba/evidencia y obtener reproduccion independiente.

## Evaluation guidance

1. Establish and retain the reference scalar implementation.
2. Measure release builds on the same device, OS, power state, screen state,
   ambient conditions, and workload.
3. Repeat each case, report distribution and warm-up, and measure sustained
   windows long enough to expose throttling.
4. Record CPU ABI, runtime-reported feature bits, worker count, compiler flags,
   native build ID, device/OS variant, and run timestamps.
5. Compare variants at equal effective work and equal safety limits. A
   faster short run is not evidence of better sustained efficiency.
6. Energy per hash requires a direct, identified power measurement (for
   example, a calibrated external meter). Battery percentage delta alone is
   not a power meter and should not be converted into joules without a
   validated model.

## x86 feature investigation

CPUID/OS support determine dispatch; nunca el nombre comercial solo.
AVX2 necesita soporte del OS para el estado vectorial y SHA x86 su feature
bit. Ambos fueron reportados en consultas previas, no probados en un kernel
minero. No compilar todo el ejecutable obligatoriamente para el ISA avanzado.
Mantener fallback y validar cada backend antes de seleccionarlo.

## Mathematical shortcut research

No technique is accepted unless it is proven to produce exactly the same
SHA-256d result and candidate set. Valid implementation optimizations (cached
invariant compression state, fewer memory moves, batching, instruction
selection) are distinct from a cryptanalytic or mathematical shortcut.
Comparison ordering may reduce average comparison work only if every
candidate is still handled exactly and no valid target hit can be excluded.

Investigar reutilizacion de dependencias y comparacion exacta, no prediccion
del hash siguiente. Reducir rondas o usar digest aproximado no produce el
SHA-256d Bitcoin requerido. Saltar nonces por IA/heuristica no tiene ventaja
demostrada y no cuenta como trabajo calculado; tampoco repetir soluciones.
Un metodo probabilistico distinto debe demostrar la distribucion/cobertura
y costo total; no contar nonces descartados como hashes completos.

Negative results are retained. If AVX2, specialized SHA x86 instructions, or a
pipeline fail to improve sustained hashes/second or hashes/joule, keep the
simpler implementation.

## Magnitud de la meta

1 TH/s exige 60.000.000.000.000 candidatos distintos en 60 s. A 15 W
hipoteticos implica 15 pJ/hash (15 J/TH); TDP no mide esa potencia.
Una CPU hipotetica de 8 nucleos a 2 GHz suma 16.000 millones de ciclos/s:
el presupuesto seria 0,016 ciclos/candidato. Esto ilustra la escala; no es
un limite formal, porque SIMD/issue width y kernels varian.
No hay evidencia de que las tecnicas enumeradas permitan esa magnitud.
Documentar resultados negativos y brecha a la meta, no inventar atajos.

MVP: referencia correcta y benchmark seguro. Ensayos de 60 s y luego
1, 5, 15, 30, 60 min solo si pasan gates termicos. Descubrimiento sin plazo;
no perseguir la meta aumentando carga cuando la politica exige reducirla.

## Feasibility

For a solo miner with hashrate `h` and network hashrate `H`, the approximate
expected time between block discoveries is `600 * H / h` seconds under a
10-minute average block interval; this is an expectation, not a guarantee.
Insert a measured device hashrate and a current, timestamped network estimate
before showing a numerical estimate. Never present it as a promised reward.

A pool share difficulty can be much lower than network difficulty, but the
pool operator's minimums, vardiff behavior, anti-abuse limits, and payout
threshold still apply. A share is a contribution/accounting unit, not a block
or payment. No compatible pool has yet been identified or tested.

## References

- [NIST FIPS 180-4](https://nvlpubs.nist.gov/nistpubs/FIPS/NIST.FIPS.180-4.pdf)
- [Bitcoin Core `getblocktemplate`](https://bitcoincore.org/en/doc/25.0.0/rpc/mining/getblocktemplate/)
- [R4: Bitcoin header serialization](https://developer.bitcoin.org/reference/block_chain.html)
- [Windows feasibility and hardware evidence](DESKTOP_FEASIBILITY.md)

## Historial

- 2026-11-29: cambia investigacion ARM por Windows x86; corrige nTime/midstate;
  registra antecedentes y meta 1 TH/s como hipotesis de capacidad no validada.

