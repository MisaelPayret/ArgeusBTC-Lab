# DHE: revision completa y viabilidad en esta computadora

Fecha: 2026-11-29. Evaluacion, no implementacion ni autorizacion para minar.

Nota posterior: este informe conserva la evaluacion previa. El usuario eligio
Windows y Bitcoin local como linea principal; [MASTER_PLAN.md](MASTER_PLAN.md)
es ahora el plan vigente. Las alternativas RandomX/ASIC aqui comparadas no
fueron elegidas y la meta 1 TH/s sigue sin demostrarse.

## 1. Dictamen

**Es mejor usar esta notebook que el telefono como laboratorio de desarrollo y
experimentacion. No recomiendo convertirla en un minador Bitcoin 24/7 para
obtener ingresos.** Mayor capacidad de CPU no resuelve la enorme diferencia
economica frente a ASICs.

Si el objetivo es experimentar con Bitcoin real: una app Windows con motor
C++ portable, limites de carga y sesiones cortas tiene sentido. Si el objetivo
es ingresos con esta CPU: evaluar RandomX/Monero seria mas apropiado, pero
cambia el proyecto y tampoco garantiza rentabilidad. Minar otra moneda y
convertirla a BTC **no es minar Bitcoin**.

Para Bitcoin con hardware especializado, la notebook puede ser un controlador
de ASICs externos. Esto no requiere hacer hashing intensivo en la notebook,
pero el ASIC tiene sus propios costos, calor, ruido y riesgo economico.

No se modificaron los objetivos del plan Android: lo siguiente es una
alternativa propuesta y una revision de sus limites, no una migracion aprobada.

## 2. Hardware observado y lo que falta medir

Consultas locales de solo lectura mediante CIM y CPUID, sin pruebas de carga:

| Elemento | Evidencia local |
|---|---|
| CPU | AMD Ryzen 7 7730U; 8 nucleos, 16 procesadores logicos |
| RAM instalada | 2 modulos de 16 GiB; 3200 MT/s reportados por CIM |
| RAM visible al sistema | Aproximadamente 31,34 GiB |
| GPU fisica detectada | AMD Radeon integrada; no se detecto GPU dedicada |
| Otro adaptador | SuperDisplay Virtual Adapter; no es capacidad de mineria adicional |
| Tipo de equipo | Chasis tipo 10 (notebook) y bateria presente |
| Instrucciones | AVX2 y AES disponibles al runtime; CPUID hoja 7, EBX bit 29 informa SHA |
| Temperatura CPU actual | No disponible en la consulta generica realizada |
| Herramientas | Runtime .NET presente, pero `dotnet --list-sdks` no mostro SDKs; no compilador C++ ni CMake en PATH |

AMD especifica 15 W de TDP por defecto, 16 MB de cache L3 y Tjmax de 95 C
para este procesador [S1]. **15 W de TDP no son 15 W medidos en el enchufe**:
el fabricante de la notebook configura potencia/refrigeracion y hay consumo
de pantalla, memoria, conversion del cargador y otros componentes.

La lectura CIM `AdapterRAM` de 512 MiB no demuestra la memoria maxima utilizable
por la GPU integrada. Tampoco implica una GPU dedicada. No se midieron canales
de memoria, potencia real, temperatura, RPM, throttling, ni hashrate.

Las instrucciones reportadas habilitan investigar kernels SHA x86, pero no
prueban velocidad, rendimiento sostenido ni seguridad termica. Los 16 hilos
logicos no equivalen a 16 nucleos fisicos ni prometen duplicar rendimiento.

**No hay un benchmark comparable del telefono y esta notebook. No es honesto
prometer una mejora de 5x, 10x o similar entre ambos.**

## 3. Revision de los veinte apartados del prompt original

Fuente: [Prompt.md](Prompt.md). Se leyeron todas las secciones 0 a 19.

| Apartado | Evaluacion | Cambio propuesto para escritorio |
|---|---|---|
| 0. Identidad y objetivo | Correcto exigir trabajo real; el objetivo economico necesita una decision previa | Separar laboratorio Bitcoin, ingresos CPU con otro algoritmo y control remoto de ASIC |
| 1. Planificar antes de programar | Buena disciplina; faltan versiones concretas, proveedor termico y factibilidad cuantificada | Gate de viabilidad y sensores antes de UI/pool; no tratar herramientas instalables como bloqueo definitivo |
| 2. Arquitectura | La separacion UI/control/hash/pool/datos es reutilizable | Nucleo C++ independiente; adaptador Windows; UI .NET ligera; eliminar dependencia Android del nucleo |
| 3. Criptografia | Conservar SHA-256/SHA-256d exactos y vectores independientes | Referencia escalar con pruebas host; luego SHA x86 y AVX2, no trasladar NEON literalmente |
| 4. Motor Bitcoin | Conservar cabecera, target, merkle, extranonce y no duplicacion | Probar byte order y rollover antes de optimizar; snapshots inmutables por trabajo |
| 5. Stratum | Requiere especificacion Bitcoin y verificar dificultad/politica de cada servidor | No asumir que una share aceptada genera ingreso; ver observaciones tecnicas y tiempos de shares |
| 6. Smart Controller | Es central y se mantiene; en Windows no hay equivalente termico universal | Control de workers, CPU cap y duty cycle; proveedor de sensores verificado y fallo seguro |
| 7. Investigacion DHE | Valida como investigacion, no como ventaja demostrada | Midstate + SHA x86 + AVX2, medidos por separado; pipeline solo si supera un bucle simple |
| 8. Benchmarking | Conservar conteos reales, repeticiones y ventanas sostenidas | Medir potencia total e incremental al enchufe, temperatura CPU y latencia de uso; abortar sin sensores |
| 9. Eficiencia y vida util | La notebook tambien tiene bateria y limite termico | Priorizar maxima eficiencia sostenible y respuesta del sistema, no ocupacion 100% |
| 10. Recompensas | Correcta distincion entre estimacion, saldo y pago | Incorporar costo electrico, comisiones, minimo de retiro, varianza y costo de desarrollo/desgaste |
| 11. UI | Siete pantallas son excesivas para demostrar viabilidad | Primera version: estado/control, benchmark y configuracion; Research/Earnings solo con datos reales |
| 12. Segundo plano | Foreground service y Doze son especificos de Android | Proceso visible y controlado por usuario, bandeja/stop, pausa al suspender; sin servicio oculto ni autostart |
| 13. Seguridad | Mantener consentimiento, TLS, validacion y secretos fuera de logs | DPAPI/Credential Manager; minimo privilegio; no desactivar antivirus ni cargar drivers dudosos |
| 14. Estructura | Reutilizar limites de responsabilidades, no carpetas Android | `native`, `desktop`, `tests`, `docs`; JNI solo para futura app Android |
| 15. Fases | Poner UI completa antes de probar viabilidad es costoso | Primero sensores/pruebas/hash/benchmark; luego decidir si vale conectar un pool y crear UI |
| 16. Aceptacion | Separar APK Android de ejecutable Windows; faltan umbrales de seguridad medibles | Instalacion Windows, stop/pausa, sensores caducados, topes, hashes exactos y servidor real sin falsos pagos |
| 17. Investigacion futura | No debe bloquear primer resultado | Posponer aprendizaje estadistico y atajos no demostrados; usar politica determinista e histeresis |
| 18. Reglas de trabajo | Mantener evidencia y transparencia | Aprobar herramientas cuando corresponda; no iniciar carga sostenida ni aceptar riesgos silenciosamente |
| 19. Instruccion final | Era entregar APK Android; esta consulta pide una evaluacion | No construir ni iniciar otro minador sin decidir primero objetivo y plataforma |

## 4. Revision de los nueve documentos del plan

| Documento | Lo aprovechable | Observaciones necesarias |
|---|---|---|
| [MASTER_PLAN.md](MASTER_PLAN.md) | Arquitectura, riesgos y distincion de hechos/estimaciones | No fija versiones ni cronograma con esfuerzo; referencia Stratum incorrecta; sigue siendo Android |
| [ARCHITECTURE.md](ARCHITECTURE.md) | Nucleo portable y estados separados de shares/pagos | Adaptadores Windows para sensores, almacenamiento y lifecycle; concretar cambios de dificultad por job |
| [RESEARCH_DHE.md](RESEARCH_DHE.md) | Hipotesis, baseline y resultados negativos | Corregir efecto de nTime sobre midstate; no suponer que pipeline o doble motor mejoran throughput |
| [BENCHMARK_PLAN.md](BENCHMARK_PLAN.md) | Repeticiones, ventanas y conteo real | Separar paralelismo de hilos y SIMD; sumar respuesta interactiva y consumo incremental/total |
| [BENCHMARK_RESULTS.md](BENCHMARK_RESULTS.md) | Declara honestamente que no hay resultados | Los calculos de este informe no son benchmarks y no deben incorporarse como resultados medidos |
| [SECURITY.md](SECURITY.md) | Consentimiento, TLS, validacion y proteccion del equipo | Windows no garantiza lectura termica sin soporte especifico; seguridad de drivers y fallo por sensor ausente |
| [ROADMAP.md](ROADMAP.md) | Gates de evidencia | Insertar viabilidad/sensores antes de grandes pantallas; no cerrar tareas Android por este informe |
| [DECISIONS.md](DECISIONS.md) | Decisiones justificadas, no simulacion, portable fallback | Las alternativas escritorio/RandomX son propuestas, no decisiones ya aceptadas |
| [PROGRESS.md](PROGRESS.md) | Estado honesto: no app, pool ni mediciones | El prompt ahora esta en `docs`; inventario anterior es historico; separar falta de herramientas de imposibilidad tecnica |

### Hallazgos tecnicos concretos

1. **Referencia Stratum equivocada.** El master plan cita el protocolo de
   aeternity como referencia. Ese documento cambia el protocolo para otra
   blockchain. Bitcoin V1 usa, entre otros, `notify` de nueve campos y `submit`
   con worker, job id, extranonce2, nTime y nonce. El nonce Bitcoin es de
   **4 bytes**, no el nonce de 8 bytes de aquella variante [S2, S3].
   Usarla como especificacion de Bitcoin podria producir shares invalidas.
2. **Midstate y tiempo.** En una cabecera de 80 bytes, nTime ocupa bytes
   68-71, nBits 72-75 y nonce 76-79, contando desde cero. Cambiar solo nTime
   no cambia los primeros 64 bytes y no invalida su midstate [S3]. Cambiar
   version/previous hash o la parte relevante de merkle root si puede hacerlo.
   Cachear segun bytes exactos, no invalidar por toda modificacion del trabajo.
3. **Limite real del midstate.** El SHA-256d general de una cabecera necesita
   tres compresiones: dos para el primer hash y una para el segundo. Reusar
   el primer bloque deja dos por nonce: ahorro de una de tres y ratio ideal
   de compresiones de 1,5x. No es una promesa de speedup real; motores
   establecidos ya emplean optimizaciones y otros costos siguen presentes.
4. **Dificultad asociada al job.** `mining.set_difficulty` se aplica segun
   semantica del servidor, tipicamente al siguiente job. No modificar
   retroactivamente el target de shares pendientes. `clean_jobs=false` no
   equivale a invalidar todos los jobs previos [S2].
5. **Maximos incompatibles.** Maximo H/s, maximo hashes/joule y minimo desgaste
   no son simultaneamente el mismo punto. La app debe elegir una frontera de
   rendimiento bajo limites, no prometer maximizar todas las magnitudes.
6. **Herramientas y distribucion.** No tener SDK/compilador hoy no prueba que el
   proyecto sea inviable; son dependencias aprovisionables. La prohibicion de
   mineria en Google Play no se convierte en una prohibicion general de
   computar hashes ni se aplica automaticamente a una app Windows.

## 5. Calculo Bitcoin: incluso el escenario generoso no conviene

### Datos y supuestos

- Dificultad BTC: **134.823.837.323.273**, consultada en
  `https://blockchain.info/q/getdifficulty`, 2026-11-29 20:49:39 UTC.
- Precio BTC: **US$60.179,24**, campo USD.last de
  `https://blockchain.info/ticker`, consulta 20:50:26 UTC.
- Subsidio utilizado: 3,125 BTC por bloque; no incluye fees de transacciones.
- 30 dias, 24 horas/dia, dificultad/precio constantes para hacer comparables
  los escenarios. No es una proyeccion de precio/dificultad futura.
- Sin comision de pool, donacion de software, rechazo/stales ni downtime.
- Hashrates elegidos para sensibilidad economica, **no medidos ni predichos
  para esta notebook**. No se encontro un benchmark SHA-256d adecuado para
  atribuir un intervalo fiable a este equipo.

Con `h` en hashes/segundo y `D` la dificultad Bitcoin:

```text
trabajo esperado por bloque ~= D * 2^32
BTC esperados = h * segundos / (D * 2^32) * 3,125
USD brutos = BTC esperados * precio
tiempo esperado de share ~= dificultad_share * 2^32 / h
```

Se usa la aproximacion convencional `D * 2^32`; la normalizacion exacta del
target de dificultad 1 cambia aproximadamente 0,0015%, irrelevante para este
dictamen. `D * 2^32 / 600` equivale a aproximadamente **965,11 EH/s**, no es
una medicion independiente de hashrate de red.

| Escenario SHA-256d | Satoshis esperados/dia | Satoshis esperados/30 dias | US$ brutos/30 dias |
|---|---:|---:|---:|
| 10 MH/s | 0,000466 | 0,01399 | 0,00000842 |
| 50 MH/s | 0,002331 | 0,06994 | 0,00004209 |
| 100 MH/s | 0,004663 | 0,13988 | 0,00008418 |
| 500 MH/s | 0,023313 | 0,69940 | 0,00042090 |
| 1.000 MH/s = 1 GH/s | 0,046627 | 1,39881 | 0,00084179 |

Son **esperanzas matematicas**, no pagos diarios ni importes cobrables.
Un servicio solo como CKPool no paga por shares: normalmente se cobra cero y
solo un bloque encontrado y aceptado da recompensa. A 100 MH/s, el tiempo
esperado por bloque seria aproximadamente **183,5 millones de anos** bajo
estos supuestos. Esto no establece una fecha ni garantiza encontrarlo.

### Shares observables, no rentabilidad

| Hashrate supuesto | Dificultad share 1 | Dificultad share 10.000 |
|---|---:|---:|
| 10 MH/s | 7,16 minutos | 49,71 dias |
| 50 MH/s | 85,90 segundos | 9,94 dias |
| 100 MH/s | 42,95 segundos | 4,97 dias |

CKPool publica dificultad inicial minima de 10.000, explica que `client-diff`
puede bajarse hasta 1 en clientes compatibles y que esas shares son feedback,
no ingresos. Desaconseja CPU/GPU y hashrates inferiores a 100 GH/s [S4].
No se comprobo la negociacion de dificultad ni se contacto un endpoint minero.
Una sugerencia de dificultad no obliga a cualquier pool a aceptarla.

### Electricidad

Tarifas hipoteticas, no la tarifa del usuario. Los W son **escenarios de
potencia**, no lecturas ni TDP traducido a consumo:

| Potencia atribuida a la actividad | kWh/30 dias 24/7 | Costo a US$0,10/kWh | Costo a US$0,20/kWh |
|---|---:|---:|---:|
| 10 W | 7,2 | US$0,72 | US$1,44 |
| 15 W | 10,8 | US$1,08 | US$2,16 |
| 25 W | 18,0 | US$1,80 | US$3,60 |
| 40 W | 28,8 | US$2,88 | US$5,76 |

Si la notebook ya estaba encendida, medir potencia incremental respecto al
mismo uso sin mineria. Si se la mantiene encendida exclusivamente para minar,
contar consumo total y el tiempo extra. No elegir la referencia que esconda
parte del costo.

A **100 MH/s, 15 W y US$0,10/kWh**, el neto modelado es aproximadamente
**-US$1,079916/mes** antes de desgaste y comisiones. Para equilibrar solo
electricidad con ese supuesto fijo de 15 W se requeririan aproximadamente
**1,283 TH/s**; no se afirma que esta notebook pueda conseguirlo.

Incluso una mejora hipotetica de 10x desde 100 MH/s deja solo
US$0,000842/mes bruto. No justifica mantener caliente una notebook ni el
trabajo de desarrollar un producto orientado a ingreso Bitcoin.

## 6. Alternativa CPU: RandomX/Monero

Esta alternativa **requiere cambiar algoritmo, cliente/pool, contabilidad y
objetivo**; no es un modo mas rapido del motor SHA-256d.

Hay una muestra externa validada de XMRig con Ryzen 7 7730U que informa
**4.398,87 H/s**, ocho workers, Linux y huge pages, en un benchmark de unos
227 segundos [S5]. No corresponde a esta computadora ni demuestra una hora
de rendimiento bajo limites conservadores. H/s RandomX no son comparables
numericamente con H/s SHA-256d.

Para planificacion, evaluar **1.000, 2.000 y 3.000 H/s** como escenarios de
carga limitada, no garantias. La cache L3 de 16 MB y la recomendacion de
2 MB/worker RandomX sugieren probar hasta ocho workers antes que activar
los dieciseis hilos logicos [S1, S6]. El uso concurrente del equipo puede
reducir el numero eficiente. No aplicar MSR tuning, drivers o cambios
privilegiados solo por mejorar una cifra.

### Economia indicativa de la alternativa

- XMR: US$404,90, ultimo trade de la API publica de Kraken
  `https://api.kraken.com/0/public/Ticker?pair=XMRUSD`, 20:51:07 UTC.
- Dificultad de referencia diaria CoinWarz para 2026-11-29:
  **819.043.450.453** [S7]. Es un valor publicado por un tercero, no lectura
  de un nodo propio ni la dificultad exacta del ultimo bloque.
- Hashrate equivalente a 120 segundos: aproximadamente 6,825 GH/s.
- Subsidio: 0,6 XMR/bloque; 120 segundos objetivo [S8].
- Intentos de obtener el estado de un nodo/explorador no dieron JSON utilizable
  o fallaron por conexion. No se presentan esos intentos como verificacion.
- 30 dias, 24/7; sin comisiones, conversion, fees, stales ni desgaste.

```text
XMR esperados = h_RandomX * segundos / D_XMR * 0,6
```

La dificultad XMR ya expresa trabajo esperado; **no multiplicar por 2^32**
como en la aproximacion de dificultad Bitcoin.

| Escenario RandomX | XMR/30 dias | US$ brutos/30 dias | Neto a 15 W y US$0,10/kWh | Neto a 25 W y US$0,20/kWh |
|---|---:|---:|---:|---:|
| 1.000 H/s | 0,001899 | 0,77 | -0,31 | -2,83 |
| 2.000 H/s | 0,003798 | 1,54 | +0,46 | -2,06 |
| 3.000 H/s | 0,005696 | 2,31 | +1,23 | -1,29 |
| 4.398,87 H/s, referencia externa | 0,008353 | 3,38 | +2,30 | -0,22 |

Los netos combinan supuestos de potencia y hashrate; **no son pares de
rendimiento/consumo medidos ni pronosticos de ganancias**. Como rango de
sensibilidad, 1-3 kH/s resulta en unos **US$0,77-2,31/mes brutos**. El
resultado puede ser negativo y cualquier margen pequeno puede desaparecer
con desgaste, tarifas, comisiones o variaciones de red/precio.

Las shares no aseguran retiro inmediato: verificar minimo de pago y esquema
de reparto. Convertir XMR a BTC depende de disponibilidad legal/local,
servicios compatibles y costos, no se presupone que sea gratis o posible
en cualquier jurisdiccion.

## 7. Politica para no sobreexigir el equipo

Estos son **limites provisionales de diseno**, no ajustes aplicados, ni
garantia de ausencia de desgaste. El OEM, refrigeracion y sensores pueden
obligar a limites inferiores.

1. No usar bateria para mineria por defecto; pausar al desconectar AC.
2. Superficie rigida, ventilacion despejada; no sesiones sostenidas si no se
   conoce temperatura CPU fiable. En bateria/calor ambiental alto, no minar.
3. Primero baseline sin mineria; luego ensayos breves con dos workers.
   Escalar solo con consentimiento y sensores validos.
4. Eco inicial: dos workers, CPU cap global de proceso 20%.
   Balanceado candidato: cuatro workers, cap 35%.
   Sostenido candidato: hasta seis workers, cap 50%, solo tras validacion.
   No asignar afinidades por numeros de CPU supuestos: consultar topologia.
5. Prioridad baja y Windows Job Object para cap CPU y finalizacion del
   proceso hijo; cap porcentual y worker count no son limites termicos ni
   electricos. Windows sigue gestionando voltaje/frecuencia [S9].
6. Objetivo termico inicial candidato: 60-70 C CPU; reducir al alcanzar
   70 C, pausar a 80 C, reanudar solo por debajo de 65 C durante 60 segundos.
   Validar sensor y requisitos OEM; 95 C Tjmax no es objetivo sostenido.
7. Sensor ausente, lectura no plausible, caducada mas de cinco segundos,
   error del proveedor o perdida del controlador: **no permitir mineria
   sostenida y parar el worker**. No sustituir CPU por ACPI/bateria.
8. Cancelacion frecuente en el motor y accion Stop; objetivo de stop/pausa
   <=1 segundo verificado con pruebas, no solo con UI.
9. Pausar en suspension y no reanudar automaticamente al volver, ni al
   iniciar Windows. No impedir suspension para sostener ingresos inexistentes.
10. Registrar consumo/rendimiento y uso interactivo. Si mas workers reducen
    hashes/joule o perjudican respuesta, elegir el perfil inferior.

`Win32_TemperatureProbe.CurrentReading` no ofrece una solucion generica: Microsoft
documenta que no se rellena con lecturas actuales [S10]. Un proveedor OEM o una
herramienta como HWiNFO/LibreHardwareMonitor puede requerir licencia, permisos
o driver. Verificar disponibilidad y seguridad antes de integrarlo; no
instalar ni aceptar cualquier driver, ni prometer sensores sin privilegios.

La GPU integrada comparte memoria y presupuesto termico con la CPU. No
activarla junto a todos los hilos para "sumar potencia". Deshabilitada por
defecto para mineria; un experimento GPU se acepta solo si mejora trabajo
util/joule manteniendo respuesta y limites. No instalar CUDA: no se detecto
GPU NVIDIA.

## 8. Arquitectura y orden recomendados si se elige escritorio

```text
Windows UI (.NET/C#; WPF para Windows como primera opcion)
  -> controlador de consentimiento, sensores y limites
  -> proceso worker supervisado dentro de Job Object
       -> C++/CMake portable para laboratorio Bitcoin
       -> SHA-256d escalar, midstate y dispatch x86 verificado
  -> cliente Bitcoin Stratum probado para el servidor elegido
  -> SQLite e historial local con origen de cada dato
```

No implementar todos los backends en la primera version. Para RandomX, usar
un motor establecido como XMRig en lugar de desarrollar uno desde cero;
revisar licencia, redistribucion, donacion por defecto y configuracion. No
descargar ejecutables dinamicamente ni alterar antivirus para hacerlo funcionar.
SQLite y DPAPI/Credential Manager sustituyen dependencias Android; Android
puede quedar posteriormente como panel remoto sin trabajo intensivo.

Orden propuesto, con estimacion de esfuerzo **no contractual**:

| Paso | Gate de salida | Esfuerzo orientativo |
|---|---|---|
| Elegir objetivo y fuentes de sensores | Laboratorio BTC / alternativa CPU / controlador ASIC explicitos | 0,5-2 dias |
| Preparar toolchain y validar telemetria | Build host y sensores ausentes/caducados manejados | 1-3 dias |
| Pruebas del hash y microbenchmark Bitcoin, o integrar motor CPU existente | Conteos verificados y referencia correcta | 2-5 dias |
| Controlador y medicion de consumo/respuesta | Stop <=1 s, pausa AC/suspension y sesiones limitadas | 2-5 dias |
| UI minima y configuracion/pool cuando proceda | Interaccion visible y datos reales; ninguna share simulada | 3-7 dias |
| Validacion sostenida/instalador | Repeticiones y registro de limites sin excederlos | 2-5 dias |

Total orientativo: 10,5-27 dias de trabajo tecnico, condicionado a sensores,
herramientas, experiencia, licencia y pool. La ruta ASIC requiere otro alcance.
No se justifica ese esfuerzo por los ingresos Bitcoin modelados.

Criterio de continuar para un producto economico: datos **medidos** de
hashrate sostenido, potencia incremental/total correcta, tarifa real y
comisiones deben producir margen suficiente con desgaste y sin degradar el
uso normal. Si no, conservar solo el laboratorio o abandonar la mineria local.

## 9. Recomendacion final y validacion realizada

- **Para investigacion:** escritorio primero, CPU con limites y sin GPU por
  defecto; reutilizar el nucleo portable y dejar Android como extension.
- **Para ingresos con esta notebook:** no Bitcoin SHA-256d. RandomX merece a
  lo sumo una prueba limitada si se acepta cambiar el objetivo; esperar
  centavos o pocos dolares brutos al mes en estos escenarios, no un negocio.
- **Para minar Bitcoin de forma competitiva:** hardware ASIC externo y analisis
  separado de electricidad/refrigeracion/inversion; la notebook solo controla.

Se leyeron los veinte apartados del prompt y los nueve documentos. Se
identifico hardware mediante consultas no destructivas; se consultaron
fuentes publicas sin enviar datos locales; se calcularon escenarios con
Node.js y se contrasto la ecuacion BTC por dificultad con la equivalente por
hashrate de red a 600 segundos.

No hubo benchmark, carga de mineria, instalacion, modificacion de energia,
conexion Stratum, share, medicion de potencia ni lectura de temperatura CPU.
No se afirma haber encontrado la configuracion optima real.

### Calculos reproducibles

Con Node.js, sin iniciar hashing ni conectarse a un pool:

```javascript
const seconds = 30 * 86400;
const btcD = 134823837323273;
const btcUSD = 60179.24;
const btcNetworkEquivalent = btcD * 2 ** 32 / 600;
for (const mh of [10, 50, 100, 500, 1000]) {
  const h = mh * 1e6;
  const btc = h * seconds / (btcD * 2 ** 32) * 3.125;
  const crossCheck = h / btcNetworkEquivalent * 144 * 30 * 3.125;
  if (Math.abs(btc - crossCheck) > 1e-18) throw Error("BTC inconsistente");
  console.log(mh, btc * 1e8, btc * btcUSD);
}
const xmrD = 819043450453; // referencia diaria de tercero
for (const h of [1000, 2000, 3000, 4398.87]) {
  const xmr = h * seconds / xmrD * 0.6;
  console.log(h, xmr, xmr * 404.9);
}
for (const w of [10, 15, 25, 40]) {
  const kWh = w / 1000 * 24 * 30;
  console.log(w, kWh, kWh * 0.10, kWh * 0.20);
}
```

## Fuentes consultadas

- S1: [AMD Ryzen 7 7730U, especificaciones del fabricante](https://www.amd.com/en/products/processors/laptop/ryzen/7000-series/amd-ryzen-7-7730u.html).
  Ficha indexada consultada; la descarga directa excedio el timeout.
- S2: [Bitcoin Wiki, Stratum mining protocol](https://en.bitcoin.it/wiki/Stratum_mining_protocol).
- S3: [Bitcoin Developer Reference, Block Headers](https://developer.bitcoin.org/reference/block_chain.html).
- S4: [CKPool, FAQ, dificultad y advertencias CPU/GPU](https://solo.ckpool.org/).
- S5: [XMRig, muestra externa validada Ryzen 7 7730U](https://xmrig.com/benchmark/2Fwh8K).
- S6: [XMRig, requisitos de memoria/cache RandomX](https://xmrig.com/docs/miner/randomx-optimization-guide).
- S7: [CoinWarz, dificultad Monero y referencia diaria](https://www.coinwarz.com/monero-difficulty).
- S8: [Monero, especificaciones tecnicas](https://docs.getmonero.org/technical-specs/).
- S9: [Microsoft, Job Object CPU rate control](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_cpu_rate_control_information).
- S10: [Microsoft, limitacion de Win32_TemperatureProbe](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-temperatureprobe).
- Datos BTC: [Dificultad Blockchain.com](https://blockchain.info/q/getdifficulty)
  y [ticker Blockchain.com](https://blockchain.info/ticker).
- Precio XMR: [API publica Kraken XMRUSD](https://api.kraken.com/0/public/Ticker?pair=XMRUSD).

Precios, dificultad y condiciones de pool cambian. Las cifras son snapshots
para comparacion tecnica y no asesoramiento ni garantia de inversion.
