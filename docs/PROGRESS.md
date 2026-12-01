# DHE Development Progress — Windows

Last updated: 2026-12-01

## Current state

- Fuente original en [Prompt.md](Prompt.md); documentos actualizados para
  Windows por eleccion del usuario. No se modifico la fuente historica.
- Objetivo: Bitcoin SHA-256d local. Meta 1 TH/s aspiracional, no demostrada.
- Fase 1 (interfaz) lista: app WPF .NET 10 `ArgeusBTCLab.exe` navegable.
  El nucleo nativo calcula SHA-256/SHA-256d y ya tiene una busqueda escalar
  acotada por lotes; no existe un worker de hashing conectado al controlador
  ni un hashrate medido.
- Modo "Datos simulados" solo para revisar el diseno: rotulado SIMULADO,
  banda de aviso, nunca se guarda.
- Hardware observado anteriormente: Ryzen 7 7730U, 8C/16T, 32 GiB instalados,
  Radeon integrada; CPUID SHA y runtime AVX2 reportados, sin benchmark.
- .NET SDK 10.0.404 instalado localmente en `.tools\dotnet` (sin cambios
  globales); CMake 4.4.4 y Visual Studio Build Tools 2022 (17.14.45, MSVC
  19.44.35230 x64) instalados. Alimentacion AC consultada por API nativa de
  Windows; el supervisor de proceso inerte existe, pero el sensor validado para
  carga y la integracion del controlador siguen pendientes.
- Hay lectura visual de temperatura siempre activa, independiente de la sesion:
  HWiNFO (die) si publica memoria compartida y, si no, la zona ACPI `\_TZ.THRM`
  (aproximada, ~8 s, verificada en este equipo: 74-77 C en reposo). La lectura
  HWiNFO sigue sin comprobarse: requiere elevacion y memoria compartida. No ejecutar
  carga sin validar sensor/supervisor; no hubo benchmark ni prueba de estres.
- Potencia medida no disponible.
- La dificultad Stratum puede convertirse offline en un share target exacto
  usando una referencia explicita; aun no esta integrada a una sesion de pool.
- No pool was selected or contacted. There are no accepted shares, account
  balances, or payments to report.

## Phase checklist

| Phase | State | Evidence / blocker |
|---|---|---|
| Research and Windows plan | Complete (documentary revision) | Arquitectura, antecedentes y limites propuestos; nada implementado |
| Windows toolchain | Partial | .NET 10.0.404, CMake 4.4.4 y MSVC 19.44 disponibles; falta validar el sensor para autorizar carga |
| UI shell (fase 1) | Complete (preview) | 9 paginas WPF, compuertas, demo rotulada; suite Release: 282 tests de Core y 62 de Desktop pasan |
| Terminal, ganancias y wallet | Complete (preview) | Calculos en vivo solo en modo simulado; wallet solo lectura (direccion publica), sin seguimiento de saldo |
| Tarifas UTE (Uruguay) | Complete (estimacion) | Pliego 01/01/2026: TRS, TRD, TRT, TGS, THE; horario 24/7 / sin punta / solo valle; IVA opcional |
| CPU telemetry and supervisor | Partial | Lector HWiNFO + respaldo ACPI (consulta), Job Object con cap duro/kill-on-close, heartbeat y guard AC fail-closed con timeout probado; guard AC/termico aun no conectado a UI, worker de hashing y sensor validado pendientes |
| SHA-256d native core | Bounded job contract | SHA-256d C++17, busqueda cancelable hasta 4096 nonces y contrato job/resultado con generation ID y verificacion de candidato; aun sin framing IPC, worker conectado ni benchmark |
| Offline benchmark | Not started | Bloqueado hasta integrar worker-core y validar sensor/controlador termico |
| Smart controller and WPF | Partial | La sesion supervisada ahora detiene el proceso ante reducir/pausar/stop; API aun sin conectar a la UI o sensor validado, sin ajuste de carga ni perfiles medidos |
| Bitcoin work/header processing | Partial | Header, coinbase/Merkle, powLimit, rangos, busqueda nonce, framing de transaccion, chequeos de coinbase y altura BIP 34 offline; sin consenso integral, contexto de dificultad ni protocolo de jobs |
| Stratum V1 | Partial | Framing, notificaciones, reconnect inerte, respuestas de suscripcion/configure/booleanas, version rolling y ensamblado de coinbase offline; sin convencion de pool validada, socket, pool conectado ni share aceptado |
| Rewards and payment verification | Not started | No pool/source configured |
| Notebook sustained validation | Not started | Ninguna medicion de carga/energia/temperatura |
| Windows release | Preview | Publicacion actual en `%LOCALAPPDATA%\Programs\Argeus BTC Lab Sensors` (destino de `publish.ps1`) y acceso directo actualizado |
| Meta 1 TH/s | Not demonstrated | Sin hashrate local ni brecha medida; no capacidad prometida |
| Android APK | Out of current scope | Ruta anterior no completada; Windows elegido |

## Facts and unverified assumptions

- 1 TH/s significa 10^12 candidatos locales distintos/s, sin remoto/ASIC
  ni otra moneda. No hay evidencia de metodo viable para este hardware.
- Precomputacion, SHA x86 y SIMD tienen antecedentes; DHE-W es hipotesis de
  integracion, no invento demostrado ni "el mas optimizado del mundo".
- A pool with a suitably low share difficulty has not been identified.
- Ni rendimiento ni potencia se midieron; los calculos de
  [DESKTOP_FEASIBILITY.md](DESKTOP_FEASIBILITY.md) son escenarios historicos,
  no benchmarks ni garantia de beneficio.

## Next actions

1. Definir framing IPC versionado/acotado y conectar el contrato nativo al
   worker supervisado. El worker actual solo emite heartbeat; no enviar trabajos
   hasta cerrar los gates de sensor y controlador.
2. Validar un sensor de CPU apto para seguridad y conectar sensor, AC,
   consentimiento y parada termica a la UI. La lectura actual es informativa;
   no autoriza carga.
3. Solo despues de esos gates, hacer un ensayo offline corto supervisado y
   medir baseline con conteos reales; no informar potencia ni eficiencia sin
   medicion directa.
4. Completar reglas de coinbase/contexto `nBits`, y luego optimizar kernels
   contra la referencia escalar con pruebas diferenciales.
5. Integrar Stratum/TLS despues de elegir y verificar compatibilidad de pool,
   dificultad, comisiones y politica de pagos; no hay conexion ni wallet
   necesarias ahora.

## Temperatura de CPU para consulta

Sin configurar nada, Argeus muestra la zona termica ACPI de Windows rotulada
«Aproximada» (fuente `ACPI · \_TZ.THRM`). Para leer el nucleo (Tctl):

1. Abrir HWiNFO64 y aceptar la solicitud de Windows solo si se confia en el
   programa. Entrar en **Sensors-only** y comprobar que la fila de CPU se
   actualiza en grados Celsius.
2. En la configuracion de HWiNFO activar **Shared Memory Support**. Mantener
   HWiNFO abierto y usar un intervalo de actualizacion menor a 5 segundos.
3. Abrir Argeus BTC Lab con **Datos simulados** desactivado. El panel y la
   barra lateral muestran la lectura aunque la sesion este detenida; el panel
   identifica la fila de origen y su hora. Si la fuente se pierde, la lectura
   y su historial se borran en lugar de mostrar un valor antiguo.
4. Si aparece «sin lectura», comprobar que HWiNFO esta abierto, que la memoria
   compartida sigue activada, que la unidad sea °C y que exista una fila de CPU
   compatible. La version gratuita desactiva esa funcion tras 12 horas y exige
   reactivarla manualmente; consultar los terminos del proveedor para cada uso.

Esta lectura es solo informativa y no valida ni habilita carga. La integracion
usa `Hwinfo.SharedMemory.Net` 4.0.0 (MIT), sin instalar controladores ni elevar
Argeus. HWiNFO es software separado; revisar sus condiciones, incluidas las de
su interfaz, antes de distribuir esta integracion:
[licencias](https://www.hwinfo.com/licenses/) y
[condiciones de interfaz](https://www.hwinfo.com/forum/threads/shared-memory-support.18/).

## Registro de esta revision

- 2026-11-29: migracion documental a Windows autorizada por el usuario.
  Corregidos Stratum Bitcoin y dependencia nTime/midstate. Conservados
  [Prompt.md](Prompt.md) y la evaluacion historica.
- Verificacion realizada: calculos de magnitud con Node.js; no hashing,
  conexiones Stratum, instalaciones ni cambios de energia. La revision
  documental no marca hechas las tareas de implementacion.
- 2026-11-30: fase 1 de interfaz. Solucion `ArgeusBTC.slnx` (Core, Desktop,
  tests). Build sin advertencias, `dotnet test` 29/29, capturas revisadas en
  modo normal y simulado, publicacion framework-dependent win-x64 y acceso
  directo verificado. Sin carga de CPU sostenida.
- 2026-11-30: Economia usa tarifas UTE (`Core\Economics\UteTariffs.cs`):
  precio marginal por kWh del minero (sin cargo fijo ni potencia), escalones
  segun consumo base del hogar, franjas valle/llano/punta y comparacion de
  tarifas. Supuestos: IVA 22 %, cotizacion UYU/USD editable (40), sin feriados.
  `dotnet test` 34/34.
- 2026-11-30: Terminal en vivo y pagina Ganancias. `Core\Economics\EarningsLedger.cs`
  acumula hashes, sats esperados, sats por shares (equivalente PPS), kWh y neto;
  `Core\Wallet\BitcoinAddress.cs` valida Base58Check y bech32/bech32m y rechaza
  claves privadas, WIF, xprv y frases semilla. La direccion publica se guarda en
  `%LOCALAPPDATA%\ArgeusBTC\wallet.json`. Etapas Acreditado/Pagado/En wallet
  quedan "no conectado" hasta `IPayoutTracker` real (fases 5-6). El neto es
  negativo en CPU: la energia cuesta ~5x10^5 veces el ingreso esperado.
  `dotnet test` 49/49; capturas revisadas.
- 2026-11-30: Interruptor global "Contar costo de la luz" (Economia y Ganancias),
  persistido en `%LOCALAPPDATA%\ArgeusBTC\preferences.json`. Apagado: los kWh se siguen
  midiendo (`EarningsLedger.UncountedKwh`) pero el neto es solo bruto; el punto de
  equilibrio muestra "no aplica" y las sesiones con luz no (toda) contada llevan "*".
  La terminal registra el cambio. `dotnet test` 50/50; capturas revisadas.
- 2026-11-30: preflight del siguiente hito. .NET 10.0.404 disponible, pero no se
  encontraron MSVC ni zonas termicas ACPI via WMI. CMake 4.4.4 y Build Tools
  2022 17.14.45 se instalaron desde winget; `cl` 19.44.35230 x64 y CMake se
  verificaron. SHA256 del instalador Build Tools verificado por winget:
  `310c13b8238876afb4e823a91112230ee2d2c5a45c431d4062af7aadedff9c4c`.
  Se agrego `WindowsPowerStatusProvider` basado en `GetSystemPowerStatus`;
  la lectura puntual fue AC conectado y el estado desconocido sigue bloqueando.
  No se instalo software/driver de sensores ni se ejecuto carga. El sensor CPU
  validado y el Job Object/heartbeat siguen pendientes; no hay benchmark ni mineria.
  Build WPF: 0 warnings/0 errors; `dotnet test` 50/50. Panel verificado: AC no
  bloquea, mientras motor, supervisor, sensor y consentimiento mantienen el stop.
  Publicada y abierta la vista previa actualizada.
- 2026-11-30: lector informativo de temperatura CPU HWiNFO con muestreo en
  segundo plano, identidad/unidad/frescura y modo ausente explicito. No sustituye
  el proveedor de seguridad, que sigue sin validar. El lector empaquetado
  `Hwinfo.SharedMemory.Net` 4.0.0 tiene SHA-256 del paquete NuGet
  `9A2C6FB89756D3E0ECB0A8BC6E8B704CD44270FFFEEDE87A6F70305FF1D32DAD`.
  La lectura fisica sigue pendiente: HWiNFO instalado exige elevacion y
  configuracion manual; no se instalaron drivers ni se solicito elevacion.
  Pruebas: 50 de Core y 21 de Desktop aprobadas; ausencia y simulacion
  verificadas en la interfaz. Publicacion local y acceso directo actualizados
  sin cerrar ni sobrescribir la instancia anterior que estaba abierta.
- 2026-11-30: respaldo ACPI para la temperatura de consulta (DHE-015).
  `AcpiThermalZoneMonitor` lee el contador PDH `Thermal Zone Information` por
  P/Invoke (sin driver, elevacion ni paquetes nuevos) y `CpuTemperatureMonitor`
  prioriza HWiNFO. Verificado en el equipo: 74,1 C desde `\_TZ.THRM` con
  HWiNFO abierto pero sin memoria compartida; la compuerta termica sigue
  bloqueando. Pruebas: 50 de Core y 24 de Desktop aprobadas. Publicado en
  `Argeus BTC Lab Sensors`; la instancia anterior abierta no se cerro.
- 2026-11-30: referencia nativa C++17 escalar de SHA-256/SHA-256d, aislada de
  la UI y sin busqueda de nonces. MSVC 19.44/CMake Release y CTest pasan
  vectores NIST, padding en limites 55/56 y bloques, entradas multibloque,
  SHA-256d y hash génesis de Bitcoin; fixtures contrastados con CPython
  `hashlib`. No benchmark ni carga sostenida. Comandos:
  `cmake -S native -B build/native -G "Visual Studio 17 2022" -A x64`;
  `cmake --build build/native --config Release`;
  `ctest --test-dir build/native -C Release --output-on-failure`.
- 2026-11-30: procesamiento offline de cabecera Bitcoin parcial en
  `native/src/bitcoin_work.cpp`: serializacion de 80 bytes, SHA-256d, `nBits`
  compacto a target positivo de 256 bits y comparacion con orden numerico
  Bitcoin. Rechaza target cero, negativo y overflow; fixtures de endianness y
  genesis pasan. No aplica pow limit de red ni procesa coinbase/merkle/jobs.
  CTest Release: 1/1; sin conexion, nonce search ni carga.
- 2026-11-30: ensamblaje offline de partes de coinbase y plegado de ramas
  Merkle en orden de bytes SHA-256d. Se verifico el coinbase del genesis hasta
  su cabecera y el orden de ramas con fixtures independientes de `hashlib`.
  La entrada del txid debe excluir witness; los helpers no validan
  transacciones, longitudes de extranonce, limites ni mensajes de pool.
- 2026-11-30: validacion de target compacto contra un powLimit explicito
  (sin asumir red) y `NonceRangeAllocator` thread-safe de intervalos
  semiabiertos. Pruebas cubren igualdad/limite, targets invalidos, nonce
  final `0xffffffff`, agotamiento y 400 asignaciones concurrentes sin
  solapamiento. CTest 1/1; .NET 74/74. Sin busqueda, pool ni carga.
- 2026-11-30: validador de snapshots de trabajo Stratum ya decodificados.
  Rechaza job ID vacio/grande, extranonces fuera de limites, demasiadas ramas,
  coinbase agregada excesiva, target de red invalido o sobre powLimit, target de
  share cero y politicas invalidas. Las sumas se validan por resta antes de
  incrementar, sin overflow. CTest Release 1/1; .NET regression 74/74.
  El validador C++ no parsea JSON, no limita asignaciones previas del parser,
  no interpreta transacciones ni verifica dificultad contextual; no hay pool,
  busqueda o carga habilitados.
- 2026-11-30: parser C# offline para un documento UTF-8 `mining.notify`.
  Rechaza documentos sobre 64 KiB por defecto antes de parsear JSON, profundidad
  excesiva, forma incorrecta, campos repetidos/desconocidos, job IDs fuera de
  limite, hexadecimal invalido, coinbase prefix/suffix agregados excesivos y
  ramas Merkle por encima del limite. Preserva el texto hexadecimal recibido,
  sin convertir endianess. Sin framing de socket, negociacion ni conexion a
  pool. Suite completa: Core 59/59 y Desktop 24/24.
- 2026-12-01: lector offline de mensajes por lineas sobre `Stream`, con buffer
  fijo de hasta limite + 2 bytes para LF/CRLF (64 KiB por defecto; maximo 1 MiB).
  Separa mensajes fragmentados, preserva bytes UTF-8, reporta fin de stream,
  longitud excesiva, linea vacia o truncada, y no reutiliza el lector despues
  de un error o cancelacion durante I/O. Tambien se corrigio la propagacion de
  excepciones por UTF-8 invalido o escapes Unicode incompletos en el parser:
  ahora devuelve `InvalidJson`. Pruebas focalizadas Stratum: 33/33; suite
  Release: Core 83/83 y Desktop 24/24. Sin socket, cuenta de pool, wallet,
  benchmark ni mineria nuevos.
- 2026-12-01: parsers offline de `mining.set_extranonce` (hex validado y
  tamanos limitados) y `mining.set_difficulty` (numero JSON positivo preservado
  exactamente). No derivan share target ni se conectan a un pool. Release:
  Core 105/105 y Desktop 24/24.
- 2026-12-01: calculo offline de share target desde difficulty decimal exacta
  y referencia explicita; rechaza entradas fuera de limite y targets cero o de
  mas de 256 bits. Pruebas focalizadas 32/32; 3.500 casos comparados con
  aritmetica racional independiente; Release: Core 137/137, Desktop 24/24 y
  build sin advertencias. Sin pool, hashrate medido ni mineria.
- 2026-12-01: parser offline de respuesta de suscripcion con ID coincidente,
  limites de estructura y valores extranonce; errores del pool no son exito.
  Pruebas focalizadas 23/23; Release: Core 160/160 y Desktop 24/24.
- 2026-12-01: validador estructural offline de transacciones sin witness,
  con CompactSize canonico, limites y truncamiento; cubre coinbase genesis y
  sus 204 prefijos truncados. No verifica consenso, scripts, montos ni
  propiedades de coinbase, y aun no se integra al job. Suite Release:
  Core 174/174 y Desktop 24/24; build sin advertencias.
- 2026-12-01: comprobacion offline de outpoint nulo y script coinbase entre
  2 y 100 bytes. No comprueba altura, valores, reglas de consenso completas ni
  witness. Release: Core 182/182, Desktop 24/24 y build sin advertencias.
- 2026-12-01: coinbase ensamblada offline en el orden prefix/extranonce1/
  extranonce2/suffix, con tamano negociado y validacion estructural; 13 pruebas
  focalizadas. Parser de respuestas booleanas Stratum valida IDs/result/error
  y no guarda texto remoto; 16 pruebas focalizadas. Release: Core 211/211,
  Desktop 24/24 y build sin advertencias. Ninguna conexion o mineria.
- 2026-12-01: parser offline de `client.show_message` conserva unicamente el
  parametro como texto acotado; rechaza formato, metodo, propiedades y encoding
  invalidos. No interpreta, renderiza ni ejecuta contenido remoto y no esta
  conectado a UI/socket. Pruebas focalizadas: 11/11; suite Release: Core
  222/222, Desktop 24/24 y build sin advertencias. Sin conexion ni mineria.
- 2026-12-01: parser offline de `mining.set_version_mask` valida el envelope y
  el `TMask` de 8 digitos hex de BIP 310 (Draft, Informational), y devuelve el
  valor uint32. No comprueba negociacion `version-rolling`, cambia estado ni
  aplica la mascara a jobs; BIP 310 exige negociacion exitosa y efecto
  inmediato, pendientes de integrar. Pruebas focalizadas: 14/14; suite Release:
  Core 236/236, Desktop 24/24 y build sin advertencias. Sin conexion ni mineria.
- 2026-12-01: parser offline de la respuesta `mining.configure` correlaciona el
  ID y extrae solo el resultado `version-rolling`; distingue habilitado,
  rechazado y error de extension, valida la mascara cuando corresponde y no
  conserva texto remoto ni resultados de otras extensiones. Pruebas focalizadas:
  14/14; suite Release: Core 250/250, Desktop 24/24 y build sin advertencias.
  Sin conexion ni mineria.
- 2026-12-01: helper C++ aplica la formula de version rolling de BIP 310 a una
  version de job, preserva los bits no negociados y rechaza `version_bits` con
  bits fuera de la mascara. No valida ni guarda el estado de negociacion y no
  construye `mining.submit`. Build nativo Release y CTest 1/1 pasan. Sin pool
  ni mineria.
- 2026-12-01: parser offline de `client.reconnect` conserva host/puerto y espera
  opcional acotados, sin ejecutar la redireccion; rechaza parametros, rangos,
  texto de host inseguro y JSON/Unicode invalido. La futura conexion sigue
  obligada a aplicar allowlist/confirmacion y TLS. Pruebas focalizadas: 16/16;
  suite Release: Core 266/266 y Desktop 24/24. Sin conexion ni mineria.
- 2026-12-01: validador opcional de altura BIP 34 compara la primera operacion
  del script coinbase con una altura explicita, incluyendo OP_1..OP_16, numeros
  little-endian minimos, bit de signo y altura genesis no aplicable. No decide
  activacion de consenso ni se integra al job. Pruebas focalizadas: 31/31;
  suite Release: Core 275/275 y Desktop 24/24.
- 2026-12-01: `SafetyGateEvaluator.CanStart` ahora requiere todas las compuertas
  obligatorias exactamente una vez. La politica termica tambien bloquea
  umbrales negativos y valores no finitos; las pruebas primero reprodujeron
  ambos casos negativos y luego pasaron. Suite Release: Core 278/278 y Desktop
  24/24. Sin carga ni mineria.
- 2026-12-01: `ThermalSafetyController` define decisiones puras para reducir
  al umbral configurado, pausar, exigir enfriamiento continuo antes de reanudar
  en modo reducido y detenerse ante sensor invalido/obsoleto o consentimiento
  retirado; la decision de stop queda enclavada durante la sesion. Cuatro
  pruebas cubren limites e interrupcion del enfriamiento.
  Sigue sin integracion con un worker; Release: Core 282/282, Desktop 24/24.
  No se inicio carga ni mineria.
- 2026-12-01: supervisor Windows con Job Object de un proceso, cap duro CPU
  configurable y terminacion al cerrar o llamar Stop. Pruebas con un proceso
  inactivo verifican stop <=1 s y kill-on-close. La primera version aceptaba
  un proceso ya iniciado; el siguiente incremento la reemplazo por lanzamiento
  suspendido y asignacion previa a reanudar. Heartbeat, IPC, integracion termica
  y validacion bajo hashing siguen pendientes. Release: Core 282/282,
  Desktop 28/28. Sin busqueda de nonces ni carga.
- 2026-12-01: `StartInJob` crea el proceso con `CREATE_SUSPENDED`, lo
  asigna al Job Object con cap CPU y kill-on-close, y lo reanuda solo despues
  de que la proteccion quedo activa. Argumentos se escapan para la linea de
  comandos Windows y el limite de longitud se valida. Pruebas con PowerShell
  inerte verifican arranque, parada, cierre e inexistencia del ejecutable.
  Release: Core 282/282, Desktop 30/30. No se ejecuto hashing ni carga.
- 2026-12-01: heartbeat por named pipe local `CurrentUserOnly`, frame fijo con
  magia y secuencia estricta; EOF, frame invalido o timeout detienen el Job
  Object. El ejecutable WPF tiene modo `--worker-heartbeat` sin UI y la prueba
  de sesion lo lanza bajo el Job Object; pruebas adicionales cubren protocolo,
  perdida de heartbeat y secuencia invalida. Suite Release: Core 282/282,
  Desktop 39/39. Esto valida IPC/supervision con un worker inerte, no hashing:
  no se conecta al controlador termico ni habilita carga.
- 2026-12-01: `WindowsWorkerSession.MonitorThermalSafetyAsync` ahora aplica el
  controlador termico durante una sesion: una lectura ausente/invalida,
  consentimiento retirado, decision de reducir/pausar o cancelacion detienen
  el proceso. Se detiene incluso en `ReduceWork` porque aun no existe un canal
  seguro para ajustar carga; no hay reanudacion automatica. Pruebas Release
  focalizadas: Desktop 6/6. El monitor no esta conectado a la UI ni autoriza
  usar la lectura ACPI/HWiNFO actual para carga; sensor y validacion real siguen
  pendientes. Sin hashing ni carga.
- 2026-12-01: el nucleo C++ agrega busqueda SHA-256d de nonce sobre rangos
  half-open, con target big-endian, cancelacion por hash y lotes limitados a
  4096 candidatos. Devuelve hashes calculados, siguiente nonce y como maximo
  un candidato; no declara shares aceptadas. CTest Release pasa. Sin benchmark,
  worker conectado, red ni carga sostenida.
- 2026-12-01: corregida la sesion supervisada: configuracion termica invalida
  detiene el worker y expone el error; si falla el heartbeat tambien se cancela
  el monitor termico. Pruebas con worker inerte reproducen ambas fallas. Los
  callbacks del sensor siguen siendo sincronos y no tienen timeout, por lo que
  su bloqueo aun no esta protegido; no autoriza hashing ni benchmark.
- 2026-12-01: pruebas nativas adicionales verifican continuacion entre lotes
  hasta el nonce Genesis y el ultimo nonce `0xffffffff` sin desbordamiento,
  con hashes contrastados mediante Python `hashlib`. CTest Release pasa; son
  pocos hashes de prueba, no benchmark ni carga sostenida.
- 2026-12-01: el guard termico ya no ejecuta callbacks de sensor ni de
  consentimiento. Un productor bloqueado no frena el guard; cada lectura se
  conserva en una cola FIFO acotada de 64 entradas, y un desborde se reporta
  como error y detiene al worker. Pruebas reproducen una lectura de 70 C
  seguida de 55 C antes del chequeo, el desborde, la caducidad monotona, las
  lecturas ausentes y la revocacion. La UI, ciclo de vida del productor y
  sensor validado siguen pendientes; Windows no garantiza tiempo de parada
  estricto ni se recuperan lecturas que el propio sensor no expone. Nada de
  esto autoriza hashing, benchmark o carga sostenida. Release: Core 282/282,
  Desktop 58/58 y CTest 1/1.
- 2026-12-01: guard AC de sesion prueba desconexion, estado desconocido y
  excepcion o bloqueo del proveedor; cualquier estado distinto de AC conectado
  detiene el worker y los errores se exponen. Poll maximo cada segundo y timeout
  de lectura de un segundo; una llamada sincrona bloqueada no puede cancelarse,
  pero no se inician lecturas adicionales. No conectado a UI ni combinado con
  un sensor termico validado; pruebas Release: Desktop 62/62, Core 282/282 y
  CTest 1/1. Sin mineria ni carga.
- 2026-12-01: contrato C++ nativo de job/result para el core: generation ID no
  nulo, header snapshot, rango nonce, target y maximo 4096 hashes. El resultado
  conserva identidad/cursor/cancelacion y el validador comprueba limites y
  vuelve a calcular cualquier candidato. Pruebas Release CTest 1/1. No es
  framing IPC; el worker supervisado sigue inerte, sin benchmark ni carga.
