# DHE Security and Safety — Windows x64

Status: requirements for implementation; no runtime security review completed.
Revision: 2026-11-29. Meta 1 TH/s nunca autoriza relajar protecciones.

## User consent and platform policy

- Mining is disabled by default and starts only after explicit user action.
- Show an understandable warning about heat, battery drain, wear, and the
  likely lack of profitability before the first run.
- Keep visible session status and immediate stop while mining. No hidden
  Windows service, stealth mode, reboot autostart, or unrelated resources.
- Distribucion Windows requiere revisar licencias, permisos, firma y canal.
  Android queda fuera del MVP; su politica Play no se trata como bloqueo
  Windows ni como permiso de distribucion general.
- No forzar frecuencias/voltajes, escribir MSR, alterar BIOS, instalar drivers
  dudosos, desactivar antivirus ni retirar protecciones termicas.

## Thermal and battery policy

- Sensor CPU validado con identidad/unidad/frescura, AC y controller healthy
  son requisitos de carga, incluidos benchmarks. Lectura ausente, no plausible,
  errada o caducada >5 s causa stop; nunca reemplazarla por bateria/ACPI.
- WMI no garantiza temperatura CPU. Validar proveedor OEM u otra integracion,
  licencia/permisos/driver; ejecutable principal sin privilegios innecesarios.
- El lector visual HWiNFO no alimenta la compuerta de mineria. Identifica CPU
  y °C, rechaza muestras caducadas y no instala drivers ni solicita elevacion.
  Su timestamp es el de la publicacion global, no prueba por si solo que cada
  sensor funcione correctamente. El mutex puede no ser accesible desde Argeus;
  no usar esta lectura para carga sin validacion independiente y supervisor.
- El respaldo ACPI (contador PDH de zona termica) es solo visual y rotulado
  "Aproximada". No identifica el die, se actualiza cada ~8 s y nunca alimenta
  la compuerta; se muestra la zona valida mas caliente para no subestimar.
- HWiNFO debe iniciarse y configurarse manualmente; en la version gratuita la
  memoria compartida se desactiva tras 12 horas. Revisar licencia y condiciones
  de la interfaz antes de distribuir o usarla en un entorno comercial.
- Politica provisional hasta validacion OEM: dos workers, cap CPU global 20%,
  reducir a 70 C, pausar a 80 C. No elevar limites para cumplir 1 TH/s.
- Reanudar solo una pausa termica bajo 65 C durante 60 s con sesion consentida,
  AC y sensor validos. Pausa por suspension/desconexion exige accion explicita.
- Job Object con CPU cap/kill-on-close, sin child breakaway, heartbeat <=5 s.
  Verificar deteccion y cancelacion; accion stop/cancelar <=1 s tras recibirla.
  El cap CPU no es limite de potencia/temperatura ni garantia de vida util.
- Desconectar AC, suspender, cerrar supervisor o error: no seguir hashando.
  No impedir suspension ni usar bateria por defecto. GPU apagada por defecto.
- Objetivo sostenido candidato 60-70 C, menor si OEM/ambiente lo requieren;
  95 C Tjmax no es temperatura objetivo. No prometer ausencia de desgaste.

## Credentials and privacy

- Never request a wallet private key or seed phrase. A public payout address is
  optional user configuration and is not secret.
- Treat pool username/password as credentials. Do not log them, include them in
  crash reports, analytics, screenshots, or exported diagnostics.
- If “remember password” is offered, default it off and use Windows
  DPAPI/Credential Manager; avoid plaintext database, backup, and clipboard paths.
- Use TLS with platform certificate validation for supported pools. Do not
  disable certificate checks or silently downgrade TLS. If a pool only offers
  plaintext, make that a separately confirmed, prominently warned choice or
  refuse it.
- Collect no device identifier or network analytics unrelated to mining.

## Network and protocol validation

- Bound line/message size, nesting, string lengths, queue depth, and outstanding
  requests. Apply connect/read/write timeouts and capped reconnect backoff.
- Validate the JSON-RPC envelope, response ID, method, parameter count, hex
  encoding, integer ranges, extranonce sizes, target and compact-bits encoding.
- Treat all remote data as untrusted input. Never evaluate it as code, shell,
  templates, or app configuration.
- Reject malformed or unknown critical job data explicitly. Do not convert a
  parse error into a successful share or a zero-valued job.
- `clean_jobs=true` cancela jobs antiguos; false no invalida por si solo.
  Cambios extranonce/target se asocian al job adecuado segun servidor.
  Connection loss o stop cancela trabajo; no enviar candidatos invalidados.
- `client.reconnect` is only an untrusted suggestion in the offline parser; it
  never authorizes credentials to an arbitrary host. Require an allowed
  destination or user confirmation, and never downgrade TLS silently.
- Scrub credentials from error text and logs. Include enough redacted context
  for debugging without serializing full sensitive messages.

## Data integrity and truthful reporting

- Keep local hash counts, submitted shares, pool responses, pool account
  balance, and confirmed transactions separate.
- Persist response status and source/time. An unanswered submission is
  `pending`/`unknown`, not accepted.
- A pool success response is not proof of block discovery or payment.
- Verify on-chain payments against a transaction and output address; never infer
  a payment from estimated earnings.
- Benchmarks must not fabricate power, temperature, hash rate, share acceptance,
  or payout data.

## Build and release

- Pin MSVC/CMake/.NET y dependencias con procedencia/checksums documentados.
- Do not download or execute native code/configuration from a pool or remote
  service.
- Keep signing keys and credentials outside source control. Document release
  provenance and reproduce builds where feasible.
- Run static analysis, dependency review, protocol parser tests, and native
  sanitizers in host tests where available. Review IPC permissions, process
  cleanup, installer and signing before Windows release.

## References

- [Windows Job Object CPU cap](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_cpu_rate_control_information)
- [WMI temperature limitations](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-temperatureprobe)
- [Architecture](ARCHITECTURE.md)

## Historial

- 2026-11-29: sustituye politica Android por proceso Windows supervisado y
  credenciales Windows. Sensor desconocido pasa de cap conservador a bloqueo
  de carga; no se implementaron ni probaron aun estas protecciones.
- 2026-11-30: lectura HWiNFO de consulta separada del gate; la validacion para
  autorizar carga y la prueba real en este equipo siguen pendientes.

