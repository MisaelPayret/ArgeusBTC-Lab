# Plan de eficiencia: mas de 4 kH/s sin superar 70-75 C

Fecha: 2026-12-04.
Estado: **plan y cuaderno de resultados; cambios pendientes de implementar**.

## 1. Objetivo y forma de trabajar

Optimizar Argeus para el Ryzen 7 7730U de esta laptop: sostener **mas de
4000 H/s reales**, preferiblemente con margen de 4200 H/s, con temperatura
habitual de **70 C o menos**, **ninguna muestra por encima de 75 C** y el
menor consumo electrico posible.

- El asistente revisa, modifica, verifica correccion y publica versiones.
- **El usuario ejecuta todas las pruebas de rendimiento y temperatura,
  con VS Code y el asistente cerrados**, y completa este mismo documento.
- No correr benchmarks, compilaciones ni perfiles pesados durante sus medidas.
- Un cambio por version experimental. Conservar una version anterior usable.
- No aplicar todas las ideas juntas: perderiamos la causa de cada resultado.
- Este documento no activa perfiles ni cambia el codigo o Windows.

El objetivo es exigente, no una promesa. El techo de 4,5 kH/s comunicado por
el usuario no es un limite fisico demostrado. La evidencia historica mas
larga registrada es **4183,6 H/s durante 1 h 52 min, maximo 81,3 C**:
ya sostiene rendimiento, pero **no cumple la nueva temperatura**.
Ver [records](HASHRATE_RECORDS.md) y el registro local
`docs/OPTIMIZACIONES.md` (pendiente de publicar junto con cambios anteriores).
Este plan se basa en el arbol de trabajo actual; algunos servicios y ajustes
citados aun no estan en el ultimo commit. Subir este documento no publica
ni valida esos cambios anteriores.
Las referencias relativas de codigo y evidencia apuntan al proyecto local.
En una rama de GitHub que publique solo este plan pueden no existir todavia;
no significan que esos componentes esten incluidos en esa rama.

### Que significa "permanentemente"

No se garantiza una frecuencia de hashes instantanea ni funcionamiento
infinito bajo cualquier ambiente. El criterio verificable sera:

1. Despues del calentamiento, **cada ventana consecutiva de 5 minutos**
   supera 4000 H/s, no solo el promedio de toda la sesion.
2. Ninguna muestra valida de CPU Tctl/Tdie supera 75 C; objetivo medio <=70 C.
3. Sin pausas/reducciones termicas, fallos del motor ni reinicios para
   esconder degradacion. Ningun rechazo por hash incorrecto atribuible al cambio.
4. Se repite primero en 2 horas y despues en 8 horas, incluyendo una sesion
   con la temperatura ambiente mas alta de uso normal.
5. Se registra toda interrupcion. Informar rendimiento durante trabajo valido
   y rendimiento efectivo de sesion por separado; no borrar los ceros.

Arranque, construccion inicial del dataset, cambio real de semilla, perdida
de red/AC o sensor no equivalen a menor velocidad del kernel, pero reducen
la disponibilidad real. Se anotan duracion y motivo. Una sesion interrumpida
no acredita continuidad; se repite despues de resolver la causa.

La proteccion por software depende del muestreo y tiene latencia: ni poner
el corte en 75 C garantiza que no exista un pico fisico entre muestras.
Se necesita margen preventivo, no operar pegado al limite.

## 2. Punto de partida y limites de la evidencia

Equipo de referencia: HP 255 G10, Ryzen 7 7730U, 8 nucleos/16 hilos,
16 MiB L3, 32 GiB DDR4-3200 doble canal, GPU integrada.

| Hallazgo | Lo que permite concluir |
|---|---|
| RandomX Fast, JIT, AES hardware y dataset compartido ya existen | No presentarlos como futuras ganancias nuevas |
| Huge pages solicitadas, contexto reutilizado por semilla/variante | Hay que verificar concesion real, no solo la opcion marcada |
| Afinidad de proceso a un logico por nucleo y 8 workers | Base actual; no es aislamiento exclusivo de nucleos |
| 12 hilos dieron alrededor de -30 % | No repetir como primera opcion |
| GPU junto a CPU redujo el total | Mantener solo CPU |
| 7/6 hilos dieron menos H/s en el barrido previo | Solo reconsiderar a igual limite termico/potencia, no para repetir el mismo ensayo |
| `PROCTHROTTLEMAX 99` no desactivo boost | Usar el selector de MHz existente, no ese supuesto atajo |
| 3,0 GHz mostro aproximadamente 3,2 kH/s con VS Code abierto | Dato contaminado; NO demuestra el rendimiento limpio a 3,0 GHz |
| La captura de sensores de esta conversacion mezclo carga y reposo | No usar su media de vatios para calcular eficiencia minera |
| XMRig CPU dio una ventaja historica corta de aproximadamente 3-5 % | Pista para investigar, no mejora transferida ni comparacion definitiva |

Con 3200 H/s de referencia hipotetica, llegar a 4000 requiere +25 % y a
4200, +31,25 %. No es razonable atribuir ese salto a quitar animaciones sin
medir. Si la referencia limpia ya da 4100-4400, la brecha es muy distinta.

No extrapolar desde otros Ryzen, no sumar porcentajes de rondas diferentes
y no confundir kH/s RandomX con MH/s SHA-256d.

## 3. Orden de prioridades

1. **Medir una referencia limpia**, confirmar sensores y paginas grandes.
2. **Observabilidad ligera** para que se puedan comparar versiones sin IDE.
3. **Eliminar trabajo accesorio**: UI, terminal, notificaciones y sondeos.
4. **Buscar el punto eficiente** de frecuencia con esa version aligerada.
5. **Optimizar el puente y motor nativo** solo con correccion demostrada.
6. **Control preventivo estable**, si el perfil fijo no basta.
7. Explorar refrigeracion, servidor remoto o hardware solo si el software
   deja una brecha demostrada; contabilizar costes completos.

Si un perfil fijo ya cumple, no agregar un regulador automatico complejo.
Si ninguno cumple, conservar el mejor compromiso y registrar la brecha;
no relajar silenciosamente 4000 H/s o 75 C para declarar exito.

## 4. Protocolo unico de medicion

### 4.1 Antes de cada ronda

- [ ] Anotar version/ID experimental y SHA-256 del EXE y DLL RandomX.
- [ ] Usar la app publicada desde el escritorio, no `dotnet run` ni debugger.
- [ ] Cerrar VS Code, asistentes, compilaciones y programas no necesarios.
- [ ] Mantener cargador, posicion, pantalla/brillo, base refrigerante y
      ventilacion iguales. No cerrar la tapa: puede alterar aire y suspension.
- [ ] Mantener bateria en estado comparable; evitar comparar carga intensa
      de bateria contra bateria llena.
- [ ] Anotar temperatura ambiente y temperatura CPU inicial.
- [ ] Nodo y P2Pool sincronizados; sin descarga inicial ni mantenimiento.
- [ ] 8 hilos, Fast, misma afinidad y politica JIT actual.
- [ ] Confirmar huge pages reales; si no se pueden observar, anotar
      **desconocido**, no "si".
- [ ] HWiNFO con CPU Tctl/Tdie, potencia y datos frescos. Mantener el mismo
      intervalo en todos los ensayos comparados; empezar con 1 s si hay picos.
- [ ] No dejar Administrador de tareas, graficos de HWiNFO ni grabacion de
      pantalla actualizandose durante toda la prueba.

Nunca desactivar protecciones para completar una ronda. Si hay tarea de
Windows inevitable, marcar la prueba como contaminada y repetir; no
desactivar Defender, Windows Update ni servicios de seguridad.

### 4.2 Proteccion termica para estas pruebas

Antes de probar perfiles mas rapidos, configurar en Seguridad una politica
coherente y conservadora, por ejemplo:

| Campo | Valor inicial propuesto |
|---|---:|
| Objetivo | 68 C |
| Reducir desde | 72 C |
| Pausar desde | 74 C |
| Reanudar bajo | 67 C |

El margen de 1 C no garantiza ausencia de sobrepaso; si se acerca o supera
75 C, detener la ronda y aumentar el margen/reducir frecuencia.
No subir los umbrales para obtener mas H/s.

**Importante sobre la implementacion actual:** el valor Objetivo no fija
por si solo un termostato de frecuencia. En Monero, reducir carga pausa
los workers; la compuerta de pausa puede terminar la sesion. No asumir una
reduccion gradual de GHz ni reanudacion automatica del minero por el texto
generico de la UI. Una ronda con estas intervenciones no cumple estabilidad.

### 4.3 Duracion y comparacion

- Exploracion: hasta 10 min de calentamiento y 20 min medidos por candidato.
  Si no hay equilibrio termico al minuto 10, prolongar y anotarlo.
- Detener antes si supera 75 C, pierde AC/sensor, aparecen errores o resulta
  claramente inviable; conservar los datos, no forzar completar.
- Finalistas: A/B/A, 30 min medidos por tramo, con misma temperatura inicial
  razonable (idealmente diferencia <=2 C) y ambiente comparable.
- Confirmacion: 2 h y despues 8 h del ganador, sin IDE.
- Si dos repeticiones difieren mas de 3 % en H/s o W, investigar la causa
  antes de adoptar. Una mejora de 1 % no es concluyente si el ruido es 3 %.

No comparar referencia Turbo fria de 30 s contra candidato caliente de
30 min. En sesiones separadas, anotar reinicios y comprobar huge pages otra vez.

### 4.4 Metricas

Preferir contadores acumulados a la cifra instantanea del Panel:

```text
H/s efectivo del tramo = (hashes_finales - hashes_iniciales) / segundos_reales
H/s por ventana = incremento de hashes / 300 s
H/J CPU = hashes_del_tramo / energia_CPU_en_julios
H/J pared = hashes_del_tramo / energia_de_red_en_julios
Si solo hay W medios: H/J aproximadamente = H/s medio / W medio
```

La potencia de CPU Package **no es consumo total del enchufe**: faltan RAM,
pantalla, ventiladores, SSD y perdidas del cargador. Para elegir el menor
consumo electrico real, preferir medidor de enchufe con energia acumulada.
Registrar tambien si la bateria se descarga enchufada: la pared sola puede
subestimar la energia total utilizada.

Registrar T media, maxima y percentil 95 si hay exportacion; porcentaje de
tiempo >70 C; H/s medio y minimo de ventanas de 5 min; potencia media,
energia, reloj efectivo si esta disponible, pausas, reinicios y rechazos.
Sin exportacion automatica, anotar hashes y hora cada 5 min en papel u otro
dispositivo. No reabrir VS Code para completar esta tabla durante el tramo.

**No usar shares reales, pagos ni el hashrate de 15 min de P2Pool como medida
principal del kernel:** tienen azar y/o ventanas distintas. Comparar hashes
calculados; verificar adicionalmente que sean validos y el trabajo llegue al pool.

## 5. Rondas que el usuario puede ejecutar sin cambiar codigo

Estas pruebas son manuales y voluntarias; el asistente no cambia Windows.
El selector CPU max. modifica el plan AC activo de todo el equipo, no solo
Argeus. Anotar el ajuste anterior y restaurarlo al terminar si no hay ganador.

### R0: referencia limpia

Conservar inicialmente 3,0 GHz y 8 hilos; medir con VS Code cerrado.
Comparar despues con el mejor perfil habitual del usuario, solo si respeta
la politica protectora. Esta referencia sustituye la observacion contaminada.

### R1: coste de interfaz

Misma frecuencia e hilos: Panel visible -> app minimizada -> Panel visible.
No cerrar la app: actualmente eso detiene minero, nodo y P2Pool.
Hacer aparte una comparacion Terminal visible/minimizada si se usa esa pagina.

Si minimizar recupera H/s o reduce W, hay evidencia para priorizar UI.
Si no cambia, no esperar una mejora grande de cosmetica.

### R2: barrido grueso de frecuencia

Con la mejor condicion visual de R1, comparar **3,0 -> 3,3 -> 3,6 GHz**.
Turbo es referencia opcional: omitirlo si los perfiles anteriores ya
alcanzan el limite de temperatura. Cada candidato se mide por separado;
no recorrerlos rapidamente dentro de una misma captura.

Un tope solicitado no equivale al reloj efectivo. Turbo permite boost,
pero no obliga a mantener la frecuencia maxima en todos los nucleos.

Si 3,6 es insuficiente en H/s pero hay margen termico, solicitar una version
con pasos de 100 MHz antes de saltar directamente a Turbo. Si 3,3 cumple y
3,0 no, explorar 3,1/3,2. Si 3,6 cumple, buscar el menor tope que aun cumpla.
Estos pasos finos **no estan en el selector estandar actual**.

### R3: 7 hilos, solo bajo una hipotesis nueva

Solo si 8 hilos no cumple temperatura/energia: comparar 7 contra 8 al mismo
tope de MHz y despues al mejor perfil termicamente valido de cada uno.
Podria liberar cache y presupuesto, pero el historial favorece 8 en H/s.
No insistir con 6 ni SMT si no aparece una mejora clara de eficiencia.

**Primera entrega de resultados recomendada:** R0 + R1 + los candidatos
seguros de R2. Con eso se elige la primera modificacion de codigo; no hace
falta ejecutar todas las posibilidades de este documento.

## 6. Trabajo de codigo por entregas pequenas

Todas estas tareas estan **pendientes**. Las rutas identifican puntos de
entrada revisados, no demuestran por si solas un cuello de botella.
Cada entrega debe incluir ID, cambios exactos, restauracion y prueba A/B.

### E1. Registro de sesion ligero y fiable

**Dependencia:** ninguna. **Alcance:** pequeno/medio.

Puntos: [estado de mineria](../src/ArgeusBTC.Desktop/Services/GuardedMoneroPoolMining.cs),
[sensor](../src/ArgeusBTC.Desktop/Services/HwinfoTemperatureMonitor.cs),
[viewmodel](../src/ArgeusBTC.Desktop/ViewModels/MoneroViewModel.cs).

- Exportar fuera del hilo UI hashes acumulados, reloj monotono, temperatura,
  fases, pausas y configuracion. Ventanas de 5 min y resumen al detener.
- Reutilizar la lectura calificada existente; no abrir otro sondeo agresivo.
  Potencia opcional real de HWiNFO, con unidades y frescura; si falta, N/D.
- Escritura en lotes, memoria acotada, vaciado al cerrar y error de escritura
  visible. No bloquear guards ni descartar errores silenciosamente.
- Identificar build y DLL; exponer paginas grandes sin afirmar que todo usa
  huge pages cuando solo se conoce el dataset.

**Aceptacion:** contadores/exportacion consistentes, tiempo de pausa incluido,
sin datos simulados ni energia inventada; errores y cierre cubiertos.
Comparar coste del registro activado/desactivado con el usuario.

### E2. UI de bajo consumo sin quitar seguridad

**Dependencia:** R1; E1 recomendable. **Alcance:** dividir en dos entregas.

E2a: [notificaciones](../src/ArgeusBTC.Desktop/ViewModels/MoneroViewModel.cs)
y [Panel](../src/ArgeusBTC.Desktop/ViewModels/DashboardViewModel.cs).
Actualmente cada progreso invalida muchas propiedades, recalcula estimaciones
y puede propagar notificaciones al Panel aunque no hayan cambiado esos datos.

- Notificar propiedades afectadas, no todo en cada evento.
- Separar frecuencia visual de frecuencia del sensor y contadores del motor.
- No reconstruir historiales `ToArray`/copias en cada acceso si una instantanea
  por actualizacion basta; no introducir cache que muestre datos viejos.
- Coalescer refrescos de graficos; bajar/pausar SOLO presentacion no visible.
- Conservar Detener, errores y transiciones de seguridad inmediatos.

E2b: [terminal](../src/ArgeusBTC.Desktop/Views/TerminalView.xaml),
[coleccion](../src/ArgeusBTC.Desktop/ViewModels/AppState.cs) y
[scroll](../src/ArgeusBTC.Desktop/Views/Views.xaml.cs).

- Ya hay virtualizacion y limite de 1500 lineas; comprobar que funcionen,
  no agregarlos como si faltaran.
- Agrupar resumen rutinario de hashes; mantener jobs, shares, errores y
  seguridad completos. Acotar tambien el registro general si crece.
- Evitar un `ScrollToEnd` encolado por linea y desplazamientos redundantes.
- Detener animaciones decorativas al ocultar/minimizar; quitar efectos caros
  solo si la comparacion lo justifica. La terminal ya limita sus fps.

**Aceptacion:** mismo calculo/estado al volver a la pagina, memoria acotada,
seguridad igual de rapida minimizada; R1 repetido para cuantificar ganancia.

### E3. Sondeos y servicios accesorios

**Dependencia:** E1 o evidencia de coste. **Alcance:** pequeno por servicio.

Puntos: servicio local `src/ArgeusBTC.Desktop/Services/MoneroStackService.cs`
(aun sin publicar), [VM Monero](../src/ArgeusBTC.Desktop/ViewModels/MoneroViewModel.cs) y
[lector de pagos](../src/ArgeusBTC.Desktop/Services/P2PoolPayoutTracker.cs).

- Separar salud/seguridad de metricas no criticas. El stack se sondea cada
  3 s; pagos cada 30 s y observador aproximadamente cada 2 min.
- Cachear datos cuyo origen no cambio y evitar serializacion/notificaciones
  repetidas, manteniendo recuperacion de fallo y estado de conexion.
- Gestionar vida de timers/suscripciones para no duplicarlos al navegar.
- El lector incremental de P2Pool ya existe: no volver a cargar todo el log.

**Aceptacion:** ninguna regresion de arranque, reconexion, pagos o apagado;
ahorro mayor que el ruido antes de sumar complejidad.

### E4. Observabilidad y estabilidad de memoria grande

**Dependencia:** E1. **Alcance:** pequeno/medio, separar ABI de UI.

Puntos: [ABI nativa](../native/src/randomx_abi.cpp),
[wrapper](../src/ArgeusBTC.Core/Engine/RandomX.cs).

El estado `UsesLargePages` describe la asignacion del contexto. La creacion
de cada VM puede caer a scratchpad de paginas normales aunque el dataset
siga en grandes. Falta distinguir ambos casos en la observabilidad.

- Informar dataset/cache y scratchpads por separado; desconocido no es exito.
- Mostrar fallback y su motivo conocido, sin abortar silenciosamente.
- Verificar que cambiar job con misma semilla/variante no reconstruye contexto.
- Vigilar fallos de pagina, presion de RAM y crecimiento durante horas.
- No purgar working sets, vaciar RAM periodicamente, desactivar paginacion,
  ni reservar dataset duplicado permanentemente.

**Aceptacion:** hashes identicos con/sin paginas grandes, liberacion correcta,
pruebas de fallback y reuso; el usuario verifica arranque frio y sesion larga.

### E5. Puente C# / C++ y lotes

**Dependencia:** E1 y referencia estable. **Alcance:** una optimizacion por build.

Puntos: [minero](../src/ArgeusBTC.Core/Engine/MoneroMiner.cs),
[P/Invoke](../src/ArgeusBTC.Core/Engine/RandomX.cs),
[busqueda nativa](../native/src/randomx_abi.cpp).

- Medir/estimar primero la fraccion real de tiempo fuera de RandomX.
- El lote actual es 64. `Search` copia blob, registra cancelacion y crea
  resultados por llamada. Evaluar buffer por VM/job y menos asignaciones
  sin compartir memoria mutable entre workers.
- Comparar 64/128/256 si hay evidencia de overhead; lotes mayores no implican
  mas cache util. El nativo ya usa pipeline `first/next/last`.
- Mantener cancelacion durante el lote, contadores exactos, nonces disjuntos,
  cambio de job y verificacion local de candidatos.
- No eliminar validacion para subir el contador de H/s.

**Aceptacion:** pruebas de hashes, limites de nonce, cambio de job y cancelacion;
sin empeorar latencia de parada ni trabajo obsoleto; mejora repetida por usuario.
No prometer decenas de puntos por reducir P/Invoke si domina el kernel.

### E6. Biblioteca RandomX, compilacion y capacidades CPU

**Dependencia:** E4/E5 o evidencia de limite nativo. **Alcance:** alto riesgo,
dividir por cambio; no empezar reescribiendo el algoritmo.

Puntos: [CMake](../native/CMakeLists.txt),
[submodulo RandomX](../native/third_party/RandomX),
[tests nativos](../native/tests/randomx_tests.cpp).

- Auditar Release, opciones realmente efectivas, dispatch JIT/AES y version
  de DLL publicada. `ARCH=native` no garantiza mejora ni afecta igual en MSVC.
- Evaluar LTO/IPO o cambio de compilador solo en build aislada y con evidencia;
  no asumir que optimizan el codigo generado por JIT.
- Contrastar una referencia CPU de XMRig solamente si las rondas anteriores
  lo justifican: mismo rx/0, hilos, MHz, termica, paginas y sin MSR.
- Investigar diferencias de AES/prefetch/JIT especificas de esta arquitectura.
  **No asumir VAES por disponer de AVX2**; comprobar CPUID y soporte OS.
- No copiar codigo con licencia incompatible. Revisar licencia antes de
  portar; una dependencia GPL puede cambiar obligaciones de distribucion.
- Mantener algoritmo/variante exigidos por el trabajo y hashes bit a bit.
  No habilitar RandomX v2 en un trabajo rx/0 como supuesta mejora.

**Aceptacion:** vectores oficiales y diferenciales pasan; no instrucciones
ilegales en CPUs soportadas; hashes validos y mejor H/J bajo 75 C.

### E7. Selector fino de frecuencia

**Dependencia:** R2. **Alcance:** pequeno.

Punto: servicio local `src/ArgeusBTC.Desktop/Services/ProcessorBoost.cs`
(aun sin publicar)
y selector de [MoneroViewModel](../src/ArgeusBTC.Desktop/ViewModels/MoneroViewModel.cs).

- Pasos de 100 MHz solo en el intervalo que encierra el candidato ganador.
- Leer de vuelta valores efectivos del plan y comunicar errores.
- Guardar/restaurar configuracion exacta previa cuando se ofrezca modo
  temporal; no asumir que siempre era Turbo.
- Explicar alcance global AC. Nunca modificar DC ni elevar potencia/voltaje.

**Aceptacion:** ajuste y restauracion verificados por el usuario; manejo de
rechazo de Windows y lectura fallida cubiertos; comparacion A/B/A del finalista.

### E8. Regulador preventivo, solo si hace falta

**Dependencia:** E1, E7 y curva medida de MHz/H/s/W/T. **Alcance:** medio,
separar politica pura y aplicacion a Windows.

Si un perfil fijo cumple incluso en ambiente calido, **omitir E8**.
Si la temperatura oscila, proponer control opt-in de frecuencia con objetivo
68-70 C, histeresis y tiempo minimo entre cambios. Bajar antes del limite,
subir lentamente y nunca superar el perfil maximo validado.

- No usar pausa/reanudacion periodica como falsa eficiencia o continuidad.
- Sensores frescos y perdida AC siempre dominan; no alterar el corte duro.
- No cambiar `powercfg` en cada muestra. Registrar decisiones y errores.
- Si no puede mantener simultaneamente H/s y temperatura, priorizar seguridad
  y mostrar "objetivo inviable con estas condiciones", no inventar exito.
- Restaurar solo lo que el modo posee; no pisar un cambio manual del usuario.

**Aceptacion:** pruebas con reloj/sensor simulados, fallos y oscilaciones;
sesion del usuario sin caza de frecuencia ni ventanas <=4000 H/s.
No se pueden garantizar picos fisicos ausentes con control software.

## 7. Posibilidades complementarias y limites

| Posibilidad | Decision |
|---|---|
| Mejor ventilacion externa, elevar base sin tapar rejillas, ambiente mas fresco | Valida; probar por separado. Menos C no demuestra menos W |
| Limpieza/mantenimiento termico | Solo si hay indicios, por servicio competente; no abrir equipo como primer experimento |
| Perfil OEM de refrigeracion/potencia oficialmente soportado | Evaluar manualmente si existe; documentar ruido y consumo de ventilador |
| Cambiar prioridad BelowNormal a Normal | Baja prioridad: solo si hay starvation medido con IDE cerrado; nunca High/Realtime |
| Cambiar afinidad o separar servicios | Solo con evidencia; la mascara de proceso actual incluye UI y servicios internos, no reserva nucleos para mineria |
| Ajustes de GC/.NET/AOT/ReadyToRun | Primero medir asignaciones; ReadyToRun ya no mostro ganancia. No forzar GC periodico |
| Liberar cache Argon2 despues de crear dataset Fast | Investigar solo si la biblioteca y vida util lo permiten; compartir/reconstruir sin carreras. Ahorrar RAM no implica mas H/s |
| Adelantar siguiente dataset | Posible continuidad, pero duplica memoria y calor temporal; no primera opcion y nunca sin medir presupuesto |
| Nodo/P2Pool en otra PC de confianza | Puede bajar calor local, no mejora del kernel. Contar consumo de ambas PCs y red |
| Dos modulos RAM iguales de doble rango | Hipotesis de hardware, no ganancia garantizada; no comprar antes de cerrar software |
| Timings/FCLK/UMA de BIOS | Sin via segura medida aqui; no cambiar BIOS ni reservar mas UMA |
| GPU integrada, SMT 12/16, pinning individual por worker | Ya desfavorables o marginales; no repetir sin hipotesis distinta |
| Menos dificultad o mas shares aceptadas locales | No aumenta hashes validos por segundo ni eficiencia del kernel |
| Undervolt, Curve Optimizer, RyzenAdj, WinRing0, MSR | Fuera de este plan; no instalar drivers vulnerables ni desactivar HVCI |
| Subir PPT/STAPM, overclock o limite termico | Contradice el objetivo; excluido |
| Desactivar sensor, caducidad, AC o verificacion de hashes | Excluido |

HWiNFO gratuito puede interrumpir memoria compartida tras 12 h. No se
elude esa limitacion. Para uso realmente prolongado hace falta una fuente
compatible y permitida por su licencia, o mantenimiento manual que implica
interrupcion. La app debe parar si pierde el sensor, nunca continuar ciega.

## 8. Verificacion de cada futura entrega

El asistente ejecutara correccion/build en una ventana separada de las
medidas del usuario. Estos comandos son para futuras modificaciones;
**no se ejecutaron como parte de escribir este plan**.

```powershell
# Desde la raiz; filtros segun archivos realmente modificados.
.\.tools\dotnet\dotnet.exe test .\tests\ArgeusBTC.Core.Tests\ArgeusBTC.Core.Tests.csproj -c Release --filter "FullyQualifiedName~RandomXTests|FullyQualifiedName~MoneroMinerTests"
.\.tools\dotnet\dotnet.exe test .\tests\ArgeusBTC.Desktop.Tests\ArgeusBTC.Desktop.Tests.csproj -c Release --filter "FullyQualifiedName~MoneroViewModelTests|FullyQualifiedName~ThermalSafetyPumpTests|FullyQualifiedName~MoneroThermalPolicyTests"
.\.tools\dotnet\dotnet.exe build .\src\ArgeusBTC.Desktop\ArgeusBTC.Desktop.csproj -c Release

# Solo cuando cambia nativo; requiere CMake/build tools disponibles.
cmake --build .\build\native --config Release --target argeus_randomx argeus_randomx_tests
ctest --test-dir .\build\native -C Release -R argeus_randomx_tests --output-on-failure
```

Los tests RandomX pueden cargar CPU: no son medicion de rendimiento y no
deben coincidir con una ronda del usuario. Agregar pruebas focalizadas del
comportamiento nuevo; no correr suites completas sin necesidad.

Tras validar, publicar la version de escritorio con el procedimiento del
proyecto, coordinando la parada: [publish.ps1](../publish.ps1) cierra la app
instalada. No publicar mientras el usuario mide. Identificar hashes de
binarios, conservar referencia y no declarar ganancia antes del A/B del usuario.

## 9. Criterio para conservar o descartar

Elegir entre perfiles que cumplen, en este orden:

1. Seguridad y validez: T maxima <=75 C, sensor/AC validos, cero hashes
   incorrectos atribuibles al cambio.
2. Estabilidad: todas las ventanas de 5 min >4000 H/s, sin pausas termicas.
3. Menor energia total de pared por hora manteniendo 1 y 2.
4. Como desempate: mejor H/J, temperatura habitual <=70 C y menor ruido.

La mejora de H/J sola no basta: 3000 H/s muy eficientes no cumplen esta meta.
4200 H/s es margen deseable, no sustituto de medir las ventanas.

Si baja temperatura pero sube energia total, llamarlo mejora termica, no
electrica. Si gana velocidad pero supera 75 C, no es candidato final.
Si la evidencia no alcanza, clasificar **inconcluso**, no aprobado.

## 10. Checklist de ejecucion

- [ ] R0: referencia limpia con 3,0 GHz.
- [ ] R1: Panel/minimizada/Panel.
- [ ] R2: candidatos seguros 3,3 y 3,6 GHz; Turbo solo si procede.
- [ ] Devolver resultados antes de iniciar cambios de motor.
- [ ] E1: registro ligero y configuracion observable.
- [ ] E2a/E2b: UI y terminal, entregas separadas segun R1.
- [ ] E3: sondeos, solo si su coste lo justifica.
- [ ] E4: observabilidad/fallback de paginas grandes.
- [ ] E5: puente/lotes, si hay overhead aprovechable.
- [ ] E6: biblioteca/compilacion, solo con evidencia y correccion.
- [ ] E7: barrido fino alrededor del ganador.
- [ ] E8: control preventivo, solo si perfil fijo insuficiente.
- [ ] Confirmacion A/B/A.
- [ ] Validacion 2 h.
- [ ] Validacion 8 h y ambiente calido.
- [ ] Perfil final documentado, publicado y recuperable.

## 11. Resultados del usuario: completar aqui

**Instruccion:** completar despues de cada ronda, no durante ella desde
VS Code. Se pueden duplicar las fichas. Dejar N/D cuando algo no se midio.
No reemplazar fallos con el siguiente intento: conservar ambos.

### 11.1 Condiciones generales

```text
Fecha:
Version/ID de referencia:
SHA-256 EXE:
SHA-256 DLL RandomX:
Windows / plan de energia:
Ajuste AC previo a las pruebas:
Cargador y estado de bateria inicial:
Base refrigerante / velocidad:
Posicion de laptop / tapa:
Temperatura ambiente:
Pantalla/brillo:
HWiNFO version / intervalo / grupos activos:
Medidor de enchufe (si existe):
Apps que quedaron abiertas:
Nodo/P2Pool local o remoto:
Observaciones:
```

### 11.2 Tabla comparativa

Los valores de esta tabla estan pendientes; no son predicciones.

| ID | Build | MHz tope / hilos | UI | Min medidos | H/s medio | Min H/s 5 min | T media / max C | W CPU / pared | H/J pared | Pausas/errores | Decision |
|---|---|---|---|---|---|---|---|---|---|---|---|
| R0 | | 3000 / 8 | | | | | | | | | |
| R1-A | | mismo / 8 | Panel | | | | | | | | |
| R1-B | | mismo / 8 | minimizada | | | | | | | | |
| R1-A2 | | mismo / 8 | Panel | | | | | | | | |
| R2-33 | | 3300 / 8 | | | | | | | | | |
| R2-36 | | 3600 / 8 | | | | | | | | | |
| R2-T | | Turbo / 8 | | | | | | | | | |
| R3 | | / 7 | | | | | | | | | |
| E__-A | | | | | | | | | | | |
| E__-B | | | | | | | | | | | |
| E__-A2 | | | | | | | | | | | |
| Final-2h | | | | | | | | | | | |
| Final-8h | | | | | | | | | | | |

### 11.3 Ficha de ronda (copiar para cada prueba)

```text
ID de ronda / fecha:
Hipotesis y UNICA variable cambiada:
Build/EXE/DLL:
VS Code y asistente cerrados: si / no
Frecuencia solicitada / reloj efectivo si disponible:
Hilos / afinidad:
Fast / variante / JIT:
Huge pages dataset / scratchpads: si / no / desconocido
Politica objetivo/reducir/pausar/reanudar:
Temperatura ambiente / inicial:
Hora inicio calentamiento / fin calentamiento:
Hora inicio medicion / fin medicion:
Hashes iniciales / finales:
Segundos reales medidos:
H/s calculado:
Menor ventana 5 min:
T media / maxima / p95:
Tiempo o muestras por encima de 70 C:
W CPU medios / energia CPU:
W pared medios / energia pared:
H/J (indicar CPU o pared):
Bateria inicial / final / se descargo en AC:
Aceptadas / rechazadas / stale (solo diagnostico):
Pausas termicas y duracion:
Desconexiones / sensor / cambios de semilla:
Carga externa o incidente:
Datos crudos / captura final:
Decision: cumple / no cumple / inconcluso
Motivo:
Que perfil deje aplicado al terminar:
```

### 11.4 Ventanas de 5 minutos

Usar diferencias de contador, no el promedio acumulado mostrado al final.

| Desde-hasta | Hashes inicio | Hashes fin | Segundos | H/s del tramo | T max C | W medios si disponibles | Incidentes |
|---|---|---|---|---|---|---|---|
| 00-05 | | | | | | | |
| 05-10 | | | | | | | |
| 10-15 | | | | | | | |
| 15-20 | | | | | | | |
| 20-25 | | | | | | | |
| 25-30 | | | | | | | |

### 11.5 Conclusiones y siguiente cambio

```text
Mejor perfil que SI cumple >4000 H/s y <=75 C:
Perfil con menor consumo total:
Margen termico hasta 75 C:
Se mantiene alrededor/debajo de 70 C:
Repeticiones A/B/A:
Confirmacion 2 h:
Confirmacion 8 h:
Condicion ambiental mas exigente validada:
Si ninguno cumple, cuanto falta en H/s y/o C:
Siguiente entrega de codigo acordada:
Ideas descartadas y evidencia:
Problemas pendientes:
```
