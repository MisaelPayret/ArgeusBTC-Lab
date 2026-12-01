# DHE Benchmark Plan — Windows x64

Status: planned; no benchmark has run. Revision 2026-11-29.
See [BENCHMARK_RESULTS.md](BENCHMARK_RESULTS.md).
1 TH/s es una meta aspiracional, no el resultado esperado de este protocolo.

## Required engine variants

Implement and label a variant only after its correctness tests pass.

| ID | Variant | Minimum comparison |
|---|---|---|
| A | Portable scalar SHA-256d | Reference implementation |
| B | Scalar SHA-256d with valid header-prefix midstate reuse | A, with identical job and nonce set |
| C | AVX2 multi-lane | B a igual workers y limites; validar cada lane |
| D | Runtime-dispatched SHA x86 interleaved | B y C en la misma notebook |
| E | DHE hybrid, combining only proven beneficial techniques | Best individually tested variant |
| P | Paralelismo de workers (eje separado, no otro algoritmo) | A-E con 1, 2, 4, 6 workers dentro de caps permitidos |

Comparar ademas con un kernel SHA-256d establecido, version/flags fijados y
licencia revisada. Ganar a scalar no implica superar software optimizado.
SHA x86 y AVX2 no garantizan mejora ni se suman como multiplicadores.
GPU se pospone hasta validar seguridad; no etiquetar NEON como kernel Windows.

## Metrics

Required, measured from a monotonic clock and actual native completion counts:

- Hashes per second and derived KH/s or MH/s with explicit SI units.
- Total completed hashes, elapsed duration, warm-up interval, and run count.
- Sustained hashrate and its variation during the run.
- Worker count, CPU cap, duty cycle, selected engine, build ID, x86 features.
- Pause duration and time to recover to its prior throughput band.
- Temperatura CPU solo con proveedor validado, nombre/unidad/frescura.
- Potencia total/incremental al enchufe cuando haya medicion identificada.
- Respuesta interactiva: p95 input->paint en UI de prueba con monotonic clock,
  sin carga y con carga. Perfil candidato no debe superar +20 ms sobre baseline.
- Latencia stop/pausa <=1 s y tiempo de recuperar tras pausa termica.

J/hash y hashes/J se publican solo con potencia medida; el sensor termico
valido es requisito para autorizar carga, no un campo opcional. TDP, lectura
de bateria y consumo de paquete no son potencia total al enchufe.

## Test windows

Primero pruebas de correccion y supervisor, luego ensayo limitado de 60 s.
Escalar a 1, 5, 15, 30 y 60 min solo tras pasar gates de AC/sensor/caps.
Tres repeticiones por caso, con cool-down a temperatura inicial comparable.
Registrar Windows/OEM, pantalla, ambiente, otros procesos y estado AC.
Abortar a 80 C, perder sensor >5 s, desconectar AC, error o stop.
Reducir desde 70 C. Valores provisionales hasta validacion OEM.

## Reproducible protocol

1. Build a release-optimized native library and record source revision/compiler
   flags/build ID.
2. Run cryptographic and mining serialization tests before benchmarking.
3. Establecer baseline reproducible sin alterar configuracion global del equipo;
   no reiniciar una maquina compartida automaticamente.
4. Keep notebook placement, ambient temperature, AC, screen, connectivity,
   and background tasks consistent. Record deviations.
5. Use deterministic, preselected input/job data for engine comparisons; keep
   nonce ranges disjoint. The offline benchmark does not need a pool.
   Registrar rangos por plantilla y los cambios de extranonce/version/time.
   No reutilizar la misma cabecera para inflar trabajo util.
6. Randomize variant order across repeated trials to reduce order/heat bias.
7. Report medians and ranges/percentiles, not only the best run. Preserve raw
   timestamped samples and disclose cancelled or thermally limited runs.
8. For pool tests, report pool, endpoint, protocol extensions, share target,
   and server response totals separately from offline hashes.
9. Keep estimated metrics visibly separate from observations and state the
   source and timestamp for each external value.

## Acceptance checks

- Each engine produces the same digest/candidate set as the reference for fixed
  known-answer, boundary, and randomized differential tests.
- Hash count is counted by completed input candidates, not loop iterations
  requested.
- Start/stop/pause does not report uncompleted work as hashes.
- Long-run samples detect interruptions and thermal throttling rather than
  averaging them away.
- Any speedup claim names the device/build/settings and includes repeated
  sustained measurements.
- No profitability claim is derived from a short synthetic benchmark.

## Criterio de mejora y afirmacion de 1 TH/s

- Mejoras pequenas se conservan solo si exceden variacion experimental y no
  empeoran limites/respuesta. Reportar medianas, dispersion y casos negativos.
- El gap `10^12 / H_s_medido` se calcula solo con baseline real.
- 1 TH/s local se declara solo con tres ensayos separados de 60 min,
  `candidatos_unicos_verificados / tiempo_total >= 10^12` en cada ensayo,
  incluidos pausas/job-switch; sin exceder caps, 80 C ni p95 +20 ms.
- A esta meta corresponden al menos 3.600.000.000.000.000 candidatos/hora.
  Verificar contadores de 64 bits, cobertura sin solapamiento y diferencias
  completas contra oracle en tests; publicar digest samples/seed y ledger de
  rangos para auditoria independiente, no almacenar trillones de hashes.
- El espacio nonce de 32 bits se agota en unos 4,295 ms a 1 TH/s: incluir
  costo real de renovar extranonce/merkle/template o rolling permitido.
- Estimacion estadistica del pool se muestra separada de throughput local.
  Equivalentes ASIC, candidatos omitidos y hashrate remoto no cumplen la meta.

## Historial

- 2026-11-29: benchmark Android/ARM sustituido por Windows/x86, gates previos
  de seguridad, respuesta interactiva y criterio de meta cientifica abierta.

