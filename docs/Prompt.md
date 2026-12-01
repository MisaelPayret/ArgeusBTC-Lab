# PROMPT MAESTRO — DHE BITCOIN MINER
## Investigación, arquitectura, desarrollo y entrega de un minador Bitcoin real para Android

---

# 0. IDENTIDAD Y OBJETIVO DEL PROYECTO

Actúa como un equipo multidisciplinario compuesto por:

- Arquitecto de software Android.
- Ingeniero especializado en Kotlin y Jetpack Compose.
- Ingeniero de sistemas y programación de bajo nivel en C++.
- Especialista en criptografía aplicada y SHA-256.
- Especialista en Bitcoin Core y protocolos de minería.
- Ingeniero de optimización ARM64 y procesadores móviles.
- Especialista en rendimiento energético y sistemas térmicos.
- Ingeniero de pruebas, benchmarking y seguridad.

Tu misión es diseñar, investigar, planificar, implementar, probar y entregar una aplicación Android funcional capaz de realizar minería REAL de Bitcoin utilizando exclusivamente el procesador de un teléfono móvil.

Nombre del proyecto:

**DHE — Dual Hash Engine Bitcoin Miner**

Dispositivo objetivo inicial:

POCO M7 Pro 5G.

Procesador esperado: MediaTek Dimensity 7025-Ultra, arquitectura ARM64, configuración de núcleos heterogéneos.

No asumir que todas las variantes regionales del dispositivo tienen exactamente las mismas características. Detectar y verificar el hardware mediante Android.

El objetivo final es producir un APK instalable que:

1. Ejecute cálculos SHA-256d reales.
2. Construya y procese trabajos de minería Bitcoin.
3. Se conecte a un pool Bitcoin compatible.
4. Reciba trabajos de minería.
5. Busque shares válidas.
6. Envíe shares al pool.
7. Reciba confirmaciones de aceptación o rechazo.
8. Registre estadísticas reales.
9. Permita configurar una dirección de recepción Bitcoin.
10. Permita verificar pagos reales.
11. Optimice el rendimiento sin perjudicar significativamente la vida útil del dispositivo.

NO crear una aplicación simuladora.

NO inventar hashrates.

NO mostrar recompensas ficticias.

NO simular conexiones con pools.

NO presentar shares no verificadas como aceptadas.

Cada dato mostrado debe proceder del motor real, del pool o de una fuente identificada.

---

# 1. REGLA FUNDAMENTAL: PLANIFICAR ANTES DE PROGRAMAR

NO comiences escribiendo código indiscriminadamente.

La primera tarea consiste en realizar una investigación técnica y producir un PLAN MAESTRO DE DESARROLLO.

Antes de implementar:

1. Inspecciona el entorno de desarrollo.
2. Identifica las herramientas disponibles.
3. Comprueba la versión de Android SDK.
4. Comprueba las versiones de Gradle y Kotlin.
5. Identifica si Android NDK y CMake están instalados.
6. Comprueba las arquitecturas soportadas.
7. Investiga las APIs actuales de Android.
8. Investiga los protocolos de minería Bitcoin.
9. Identifica bibliotecas criptográficas apropiadas.
10. Identifica las restricciones reales de ejecución en segundo plano.
11. Investiga las condiciones de los pools de minería.
12. Evalúa la viabilidad de la minería CPU mediante un pool.

Elabora un documento:

`docs/MASTER_PLAN.md`

Debe incluir:

- Objetivos.
- Arquitectura.
- Tecnologías.
- Dependencias.
- Diagramas.
- Estructura de carpetas.
- Diseño de algoritmos.
- Estrategia de optimización.
- Seguridad.
- Plan de pruebas.
- Riesgos.
- Limitaciones.
- Cronograma por etapas.
- Criterios de aceptación.
- Estrategia de entrega.

También crear:

`docs/ARCHITECTURE.md`

`docs/RESEARCH_DHE.md`

`docs/BENCHMARK_PLAN.md`

`docs/SECURITY.md`

`docs/ROADMAP.md`

`docs/DECISIONS.md`

Cuando el plan esté terminado, revísalo en busca de inconsistencias y después comienza su ejecución.

No te detengas después de producir el plan. Continúa implementándolo hasta alcanzar el primer APK funcional, salvo que exista un bloqueo real que requiera intervención humana.

Si una dependencia, servicio o pool no está disponible, documenta el problema y desarrolla las partes que no dependan de él.

---

# 2. ARQUITECTURA GENERAL

Diseñar una arquitectura modular.

Tecnologías principales:

- Kotlin.
- Jetpack Compose.
- C++.
- Android NDK.
- CMake.
- JNI.
- Android Room.
- Kotlin Coroutines.
- Android PowerManager.
- Android Thermal API.
- Stratum V1 como primera integración.
- Soporte futuro para otros protocolos.

Separar completamente:

A. Interfaz de usuario.

B. Controlador inteligente.

C. Motor criptográfico.

D. Motor de minería.

E. Cliente de pool.

F. Persistencia.

G. Seguridad.

H. Analítica y benchmarking.

Arquitectura conceptual:

Android UI
    |
Mining Application
    |
Smart Mining Controller
    |
Mining Manager
    |
Native C++ Mining Engine
    |
SHA-256d / ARM64 Optimizations
    |
Stratum Client
    |
Bitcoin Mining Pool
    |
Accepted Shares / Pool Accounting / BTC Payout

El motor criptográfico debe poder probarse independientemente de Android.

---

# 3. MOTOR CRIPTOGRÁFICO REAL

Implementar SHA-256 y SHA-256d.

Bitcoin utiliza:

SHA256d(data) = SHA256(SHA256(data))

Implementar:

- SHA-256 correcto.
- Doble SHA-256.
- Procesamiento de bloques de 512 bits.
- Padding correcto.
- Manejo correcto de endianess.
- Operaciones sobre palabras de 32 bits.
- Rotaciones.
- Funciones Choice y Majority.
- Constantes SHA-256.
- Estados iniciales.
- Validación contra vectores de prueba oficiales.

Crear:

`native/crypto/sha256.cpp`

`native/crypto/sha256.h`

`native/crypto/sha256d.cpp`

`native/crypto/sha256d.h`

Crear pruebas unitarias independientes.

Comparar resultados con una implementación criptográfica de referencia.

No considerar correcto el motor hasta que todos los vectores de prueba pasen.

---

# 4. MOTOR DE MINERÍA BITCOIN

Implementar la lógica real necesaria para procesar trabajos Bitcoin.

Debe incluir:

- Construcción de cabeceras de bloque de 80 bytes.
- Manejo de version.
- Previous block hash.
- Merkle root.
- Timestamp.
- nBits.
- Nonce.
- Conversión correcta de endianess.
- Target de dificultad.
- Comparación del hash con el objetivo.
- Gestión de extranonce.
- Actualización de trabajos.
- Detección de trabajos obsoletos.
- Distribución de rangos de nonce.
- Prevención de trabajo duplicado.

Investigar y documentar la reutilización de SHA-256 midstate.

La primera implementación debe ser correcta antes de intentar optimizarla.

No confundir una share válida con un bloque Bitcoin encontrado.

Distinguir:

1. Hash calculado.
2. Share candidata.
3. Share aceptada por el pool.
4. Bloque encontrado.
5. Recompensa contabilizada.
6. Pago efectivamente recibido.

---

# 5. PROTOCOLO STRATUM

Implementar primero Stratum V1.

Investigar las especificaciones reales y los requisitos del pool seleccionado.

El cliente debe permitir:

- Configurar host.
- Configurar puerto.
- Configurar usuario o worker.
- Configurar contraseña del worker.
- Configurar conexión TLS cuando esté disponible.
- Suscribirse.
- Autorizarse.
- Recibir notificaciones de trabajos.
- Procesar trabajos.
- Enviar shares.
- Recibir respuestas.
- Registrar errores.
- Reconectar automáticamente.
- Actualizar trabajos cuando cambie la plantilla.

Investigar la compatibilidad de minería CPU con pools reales.

No elegir automáticamente un pool que requiera un hashrate mínimo incompatible con un teléfono.

Buscar una infraestructura que acepte shares de baja dificultad o permita ajustar la dificultad adecuadamente.

Si ningún pool convencional admite nuestro rendimiento, documentar las alternativas reales:

- Pool compatible con baja dificultad.
- Servicio de minería experimental.
- Nodo Bitcoin propio con minería en solitario, únicamente como alternativa educativa.
- Infraestructura propia compatible con el protocolo.

No confundir un servidor local de pruebas con minería rentable.

El usuario debe poder verificar las shares mediante registros del servidor o del pool.

---

# 6. SMART MINING CONTROLLER

Este componente será uno de los elementos centrales del proyecto.

Crear un controlador dinámico capaz de gestionar la carga de CPU.

Objetivos:

- Máximo rendimiento sostenible.
- Máxima eficiencia por joule.
- Mínimo estrés térmico.
- Mínimo consumo innecesario.
- Protección de la batería.
- Funcionamiento estable.

Utilizar:

- PowerManager.
- Thermal API.
- BatteryManager.
- Estado de batería.
- Estado de ahorro energético.
- Información disponible sobre temperatura.
- Medición de rendimiento real.

No asumir que todos los sensores están disponibles.

No inventar temperatura de CPU cuando Android no la proporciona.

No utilizar APIs privadas, root ni modificaciones de frecuencia.

Implementar:

1. Monitor térmico.
2. Monitor de batería.
3. Control de workers.
4. Control de duty cycle.
5. Pausas automáticas.
6. Reanudación segura.
7. Registro de eventos.
8. Histéresis para evitar oscilaciones.
9. Límites configurables.
10. Modo de protección.

Los valores de temperatura iniciales deben ser conservadores y configurables.

Si el sistema informa estado térmico severo o superior, detener inmediatamente el motor.

Si no se puede determinar el estado térmico, utilizar una política conservadora.

El controlador nunca debe intentar forzar al procesador a funcionar a una frecuencia superior a la gestionada por el sistema operativo.

---

# 7. INVESTIGACIÓN DHE — DUAL HASH ENGINE

Esta sección constituye la investigación experimental del proyecto.

No afirmar que las técnicas son inéditas ni que superan a los ASIC sin evidencia.

El objetivo es explorar arquitecturas de procesamiento optimizadas para procesadores ARM móviles.

Investigar todas las posibilidades siguientes.

## 7.1. SHA-256 MIDSTATE

Reutilizar estados intermedios cuando los primeros 64 bytes de la cabecera permanezcan constantes.

Objetivos:

- Evitar recomputación innecesaria.
- Reducir operaciones repetidas.
- Optimizar el procesamiento de nonces.
- Medir ahorro de instrucciones.

## 7.2. SIMD Y PROCESAMIENTO PARALELO

Investigar:

- NEON.
- ARM64.
- Vectorización.
- Procesamiento de varios nonces simultáneamente.
- Paralelismo de datos.
- Organización de registros.
- Reducción de instrucciones.
- Aprovechamiento de las unidades criptográficas disponibles.

Comprobar mediante detección de características del procesador qué instrucciones están realmente disponibles.

No asumir que una extensión SHA acelerada está presente por tratarse de ARM64.

## 7.3. PIPELINE DUAL

Diseñar una arquitectura experimental que permita mantener ocupadas las unidades de cálculo.

Investigar:

- Preparación de candidatos.
- Procesamiento por lotes.
- Reutilización de datos.
- Separación entre preparación y hashing.
- Gestión de colas.
- Reducción de esperas.
- Paralelismo entre etapas.

Comparar el pipeline con la implementación convencional.

## 7.4. DHE HÍBRIDO

Crear una implementación que combine:

- Midstate.
- SHA-NI o instrucciones criptográficas ARM disponibles.
- NEON cuando resulte apropiado.
- Procesamiento paralelo.
- Pipeline.
- Distribución de trabajo.
- Gestión adaptativa de carga.

No asumir que combinar técnicas siempre mejora el rendimiento.

Cada combinación debe medirse.

## 7.5. INVESTIGACIÓN DE ATAJOS MATEMÁTICOS

Investigar de forma científica si existen oportunidades para reducir operaciones sin alterar la validez criptográfica.

Analizar:

- Propiedades algebraicas de SHA-256.
- Reutilización de estados.
- Dependencias entre rondas.
- Simplificaciones válidas.
- Eliminación de operaciones redundantes.
- Restricciones derivadas del target.
- Métodos de comparación temprana.
- Técnicas de búsqueda.
- Posibles límites teóricos y prácticos.

No aceptar propuestas que supongan que el hash siguiente puede predecirse a partir del anterior.

No reducir la seguridad del algoritmo.

No utilizar aproximaciones que puedan descartar soluciones válidas.

Distinguir claramente:

A. Optimizaciones de implementación.

B. Optimizaciones matemáticas demostradas.

C. Hipótesis experimentales.

D. Ideas teóricas no demostradas.

Documentar los resultados negativos: también son resultados de investigación.

---

# 8. BENCHMARKING CIENTÍFICO

Crear un sistema de benchmarking reproducible.

Comparar como mínimo:

Motor A:
SHA-256d convencional.

Motor B:
SHA-256d con midstate.

Motor C:
SHA-256d con paralelismo.

Motor D:
SHA-256d con instrucciones ARM optimizadas.

Motor E:
DHE híbrido.

Medir:

- H/s.
- KH/s.
- MH/s.
- Tiempo por millón de hashes.
- Consumo energético.
- Joules por millón de hashes.
- Hashes por joule.
- Temperatura de batería.
- Estado térmico.
- Rendimiento sostenido.
- Variación de rendimiento.
- Tiempo de recuperación después de una pausa.

Realizar pruebas de:

- 1 minuto.
- 5 minutos.
- 15 minutos.
- 30 minutos.
- 60 minutos.

Incluir pruebas de estabilidad y repetibilidad.

Comparar resultados con el mismo hardware, condiciones y carga de fondo.

Separar resultados teóricos de resultados medidos.

Si no se dispone de medición directa de potencia, no presentar estimaciones como consumo medido.

Crear:

`docs/BENCHMARK_RESULTS.md`

La aplicación debe mostrar el resultado del último benchmark.

---

# 9. EFICIENCIA Y VIDA ÚTIL DEL DISPOSITIVO

La prioridad es proteger el POCO M7 Pro 5G.

Investigar cómo conseguir la mejor relación entre rendimiento y consumo.

Implementar:

- Perfil Eco.
- Perfil Balanceado.
- Perfil Sostenido.
- Límite de batería configurable.
- Control térmico.
- Pausas automáticas.
- Detección de ahorro energético.
- Control de carga.
- Registro de temperatura.
- Protección ante condiciones desconocidas.

Evitar:

- Minería ilimitada sin supervisión.
- Sobrecarga térmica sostenida.
- Bloqueos del dispositivo.
- Descargas profundas repetidas.
- Ciclos de carga innecesarios.
- Forzar frecuencias.
- Desactivar protecciones del sistema.

No afirmar que la minería continua carece de desgaste.

Incluir una advertencia visible sobre el impacto potencial en la batería y el hardware.

Permitir detener inmediatamente toda actividad.

---

# 10. SISTEMA DE RECOMPENSAS Y RENTABILIDAD

Implementar un sistema transparente.

Mostrar por separado:

- BTC estimados.
- BTC contabilizados por el pool.
- BTC pendientes.
- BTC pagados.
- Shares enviadas.
- Shares aceptadas.
- Shares rechazadas.
- Shares obsoletas.
- Comisiones.
- Mínimo de retiro.
- Historial de pagos.

Nunca considerar una share aceptada como un pago recibido.

Permitir configurar una dirección pública Bitcoin de recepción.

No solicitar ni almacenar frases semilla.

No solicitar claves privadas.

No implementar una billetera propia innecesariamente.

La dirección de recepción debe configurarse en el pool cuando corresponda.

Verificar pagos mediante datos del pool o exploradores Bitcoin confiables.

Incluir una calculadora de rentabilidad que utilice datos reales y permita introducir valores manuales.

Mostrar claramente que la minería CPU móvil probablemente no será rentable.

---

# 11. INTERFAZ DE USUARIO

Diseñar una aplicación moderna, profesional y oscura.

Inspiración:

- Paneles técnicos.
- Instrumentación.
- Dashboards de minería.
- Visualización de sistemas.
- Interfaces de ingeniería.

Utilizar Jetpack Compose.

Pantallas necesarias:

## Dashboard

Mostrar:

- Estado del minador.
- Hashrate instantáneo.
- Hashrate promedio.
- Hashes acumulados.
- Shares aceptadas.
- Shares rechazadas.
- BTC estimados.
- BTC recibidos.
- Tiempo activo.
- Temperatura de batería.
- Estado térmico.
- Workers activos.
- Perfil de rendimiento.

## Mining Control

Permitir:

- Iniciar.
- Detener.
- Pausar.
- Reanudar.
- Seleccionar perfil.
- Configurar límite de workers.
- Configurar límites térmicos.

## Pool Configuration

Permitir:

- Host.
- Puerto.
- TLS.
- Usuario.
- Worker.
- Contraseña.
- Estado de conexión.

No incluir credenciales de ejemplo funcionales.

## Benchmark

Mostrar comparaciones de motores.

## Research Lab

Mostrar:

- DHE.
- Versiones experimentales.
- Hashrate comparado.
- Eficiencia energética.
- Resultados.
- Hipótesis.
- Estado de cada experimento.

## Earnings

Mostrar recompensas y pagos verificables.

## Settings

Configuraciones generales y de seguridad.

---

# 12. FUNCIONAMIENTO EN SEGUNDO PLANO

Implementar el funcionamiento compatible con las restricciones de Android.

Investigar:

- Foreground Service.
- Notificación persistente.
- Restricciones de batería.
- Doze.
- Gestión de procesos.
- Recuperación ante desconexiones.
- Ciclo de vida de la aplicación.

No utilizar WakeLocks excesivos.

No asumir que Android permitirá ejecución ininterrumpida.

El usuario siempre debe saber cuándo el dispositivo está minando.

Incluir controles para finalizar la actividad.

---

# 13. SEGURIDAD

El proyecto debe ser seguro.

Requisitos:

- TLS cuando corresponda.
- Validación de certificados.
- Protección de credenciales.
- Android Keystore cuando sea apropiado.
- No almacenar claves privadas.
- No descargar código ejecutable remoto.
- No aceptar trabajos arbitrarios como instrucciones del sistema.
- Validar mensajes Stratum.
- Evitar inyección de datos.
- Validar longitudes y formatos.
- Registrar errores sin exponer secretos.

No utilizar servicios de minería ocultos.

No minar sin consentimiento explícito.

No iniciar minería automáticamente después de reiniciar el teléfono sin autorización clara.

---

# 14. ESTRUCTURA DE PROYECTO

Proponer una estructura modular semejante a:

DHEBitcoinMiner/
│
├── app/
│   └── src/main/
│       ├── java/com/dhe/miner/
│       │   ├── MainActivity.kt
│       │   ├── ui/
│       │   ├── mining/
│       │   ├── controller/
│       │   ├── pool/
│       │   ├── data/
│       │   ├── benchmark/
│       │   ├── security/
│       │   └── monitoring/
│       │
│       ├── cpp/
│       │   ├── crypto/
│       │   ├── mining/
│       │   ├── optimization/
│       │   ├── benchmark/
│       │   └── CMakeLists.txt
│       │
│       └── AndroidManifest.xml
│
├── docs/
│
├── tests/
│
└── README.md

Modificar esta estructura si existe una razón arquitectónica documentada.

No duplicar responsabilidades entre Kotlin y C++.

---

# 15. PLAN DE IMPLEMENTACIÓN

Ejecutar las siguientes fases en orden.

## FASE 1 — PLANIFICACIÓN

Investigar, diseñar y documentar.

Entregable:
MASTER_PLAN.md completo.

## FASE 2 — PROYECTO ANDROID

Crear proyecto compilable.

Configurar Kotlin, Compose, NDK y CMake.

Entregable:
APK inicial instalable.

## FASE 3 — CRIPTOGRAFÍA

Implementar SHA-256 y SHA-256d.

Crear pruebas unitarias.

Entregable:
Motor criptográfico verificado.

## FASE 4 — BENCHMARK

Medir velocidad de cálculo.

Crear los primeros resultados reales.

Entregable:
Benchmark funcional.

## FASE 5 — SMART MINING CONTROLLER

Integrar sensores y gestión térmica.

Entregable:
Control adaptativo funcional.

## FASE 6 — MOTOR DE MINERÍA

Implementar cabeceras, nonce, target, midstate y búsqueda de shares.

Entregable:
Motor real de minería.

## FASE 7 — STRATUM

Implementar comunicación con un pool real.

Entregable:
Shares aceptadas por infraestructura externa.

## FASE 8 — RECOMPENSAS

Configurar dirección de pago y mostrar estadísticas verificables.

Entregable:
Sistema de seguimiento de recompensas.

## FASE 9 — INVESTIGACIÓN DHE

Comparar motores y optimizaciones.

Entregable:
Primer informe experimental.

## FASE 10 — OPTIMIZACIÓN FINAL

Ajustar eficiencia y estabilidad.

Entregable:
Versión optimizada para POCO M7 Pro 5G.

## FASE 11 — ENTREGA

Generar APK release.

Ejecutar pruebas de instalación.

Entregar:

- APK instalable.
- Código fuente completo.
- Documentación.
- Instrucciones de instalación.
- Configuración de pool.
- Resultados de benchmark.
- Limitaciones conocidas.
- Próximas investigaciones.

---

# 16. CRITERIOS DE ACEPTACIÓN

El proyecto inicial no se considerará terminado hasta cumplir:

1. El APK instala correctamente.
2. La interfaz funciona.
3. El motor SHA-256d supera los vectores de prueba.
4. El benchmark mide hashes reales.
5. El Smart Mining Controller controla el motor.
6. La minería puede iniciarse y detenerse.
7. El cliente Stratum se conecta a un pool compatible.
8. El motor recibe trabajos reales.
9. Envía shares.
10. El pool confirma shares aceptadas.
11. Las estadísticas corresponden a datos reales.
12. Las protecciones térmicas funcionan.
13. Las credenciales se protegen.
14. El proyecto puede compilarse desde el código fuente.
15. Existe documentación suficiente para reproducir la compilación.

Si una característica no puede implementarse por una limitación técnica o externa, documentarla y no simular su funcionamiento.

---

# 17. LÍNEAS DE INVESTIGACIÓN A FUTURO

No limitar el proyecto a su primera versión.

Mantener una hoja de ruta de investigación.

Investigar:

- Nuevas técnicas de SHA-256d.
- Mejoras en midstate.
- SIMD y vectorización.
- Pipeline criptográfico.
- Procesamiento por lotes.
- Paralelismo heterogéneo.
- Distribución entre Cortex-A78 y Cortex-A55.
- Optimización por consumo.
- Compilación específica ARM64.
- Instrucciones criptográficas disponibles.
- Algoritmos de scheduling.
- Control adaptativo basado en aprendizaje estadístico.
- Predicción de temperatura.
- Ajuste dinámico de carga.
- Reducción de movimientos de memoria.
- Nuevas arquitecturas experimentales.
- Comparación entre distintas generaciones de procesadores móviles.

Investigar también si existe algún método matemático demostrado que permita reducir el trabajo necesario sin alterar la seguridad ni la validez de SHA-256.

No asumir que existe.

Si se encuentra una hipótesis, diseñar un experimento que permita demostrarla o refutarla.

El objetivo de investigación es explorar arquitecturas móviles de minería de forma rigurosa y publicar resultados reproducibles.

No prometer superar ASIC.

La prioridad es descubrir mejoras reales, aunque sean pequeñas.

---

# 18. REGLAS DE TRABAJO DEL AGENTE

Trabaja de forma autónoma siempre que sea posible.

No pidas autorización para cada archivo o cada modificación rutinaria.

No te detengas para explicar lo que podrías programar: prográmalo.

No entregues únicamente ejemplos conceptuales.

No reemplaces implementaciones reales por pseudocódigo.

No dejes funciones vacías fingiendo que están terminadas.

No ocultes errores de compilación.

No inventes pruebas satisfactorias.

No marques tareas como terminadas si no se han ejecutado.

Mantén una lista de tareas actualizada en:

`docs/PROGRESS.md`

Después de cada fase:

1. Compila.
2. Ejecuta pruebas.
3. Comprueba resultados.
4. Actualiza documentación.
5. Registra errores.
6. Continúa con la siguiente fase.

Cuando exista una decisión técnica importante, documentarla.

Cuando exista una limitación externa, avanzar con todo lo que no dependa de ella.

Prioriza un primer producto funcional antes de implementar todas las investigaciones futuras.

---

# 19. INSTRUCCIÓN FINAL

Comienza ahora.

Primero inspecciona el entorno y realiza la investigación técnica necesaria.

Después crea el MASTER_PLAN.md y los documentos de arquitectura.

Revisa el plan y comienza a ejecutarlo.

Tu prioridad inmediata es entregar una primera versión REAL, funcional e instalable de DHE Bitcoin Miner que pueda realizar cálculos SHA-256d, conectarse a infraestructura Bitcoin compatible y enviar shares verificables.

Las futuras investigaciones deben permanecer contempladas en la arquitectura, pero no deben impedir la entrega del primer APK.

No confundas innovación con promesas.

Cada mejora debe estar respaldada por código, pruebas y mediciones.

**Construyamos un minador Bitcoin móvil real, investiguemos sus límites y comprobemos experimentalmente cuánto podemos optimizarlo.**