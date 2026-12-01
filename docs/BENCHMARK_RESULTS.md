# DHE Benchmark Results — Windows x64

Status: no results available.

The portable native SHA-256/SHA-256d reference and its C++ tests build and
pass known-answer vectors. It does not search nonces and has not been
benchmarked. There are no measured mining hashes/second, thermal samples,
energy measurements, pool shares, or profitability results to publish.

| Engine | Device/build | Duration | Hashes/s | Thermal/power evidence | Status |
|---|---|---:|---:|---|---|
| A — scalar SHA-256d | MSVC 19.44, x64, correctness build only | — | — | — | Implemented; not benchmarked |
| B — midstate | — | — | — | — | Not implemented |
| C — AVX2 multi-lane | — | — | — | — | Not implemented |
| D — SHA x86 interleaved | — | — | — | — | Not implemented; no kernel verification |
| E — DHE hybrid | — | — | — | — | Not implemented |

Do not replace missing values with estimates or benchmark figures from another
device. Add a row only after a reproducible run following
[BENCHMARK_PLAN.md](BENCHMARK_PLAN.md).

Meta 1 TH/s: **no demostrada**. Brecha desde baseline: **no calculable**,
porque no existe hashrate local medido. Las cifras hipoteticas de
[DESKTOP_FEASIBILITY.md](DESKTOP_FEASIBILITY.md) y los presupuestos de ciclos/
energia en [RESEARCH_DHE.md](RESEARCH_DHE.md) no son benchmarks.

## Historial

- 2026-11-29: plan migrado a Windows; ninguna medicion previa convertida en
  resultado. Todas las filas siguen pendientes.
- 2026-11-30: C++17 SHA-256/SHA-256d escalar compila con MSVC 19.44 y pasa
  vectores NIST, limites de padding y encabezado génesis de Bitcoin. No se
  ejecutó búsqueda de nonces ni benchmark; la fila A sigue sin throughput.

