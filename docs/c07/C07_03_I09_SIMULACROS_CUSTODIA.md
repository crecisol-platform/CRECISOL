# C07-03 I09 — cinco simulacros y verificación de custodia

Estado: candidato de implementación parcial SEC-03/06/07/09, base dev `8a50df3cedb02049a6c2ae984207447d5fad1538` (I08). Se reutiliza el [modelo canónico](C07_02_MODELO_AMENAZAS_INCIDENTES.json), la política I01, ledger I02 y codec I05 sin cambios. Se incorpora en Infrastructure una política criptográfica sin efectos externos de cadena de custodia de seis entradas, SHA-256 con serialización tipada y separación de dominio, tenant/sucursal/realm/incidente, motivo, identificador de evidencia, actor, hora UTC y digest de artefacto y del anterior. Verificar con cantidad y raíz final leídas de eventos comprometidos, no con una raíz elegida por el solicitante. No firma ni sustituye almacenamiento de evidencia autenticado, autoridad o retención de producción; los metadatos completos de custodia solo viven en memoria durante el ejercicio.

## Simulacros de laboratorio

Los cinco motivos canónicos RB-01..05 recorren RECIBIDO → TRIADO → CONTENIDO → INVESTIGADO → RECUPERADO → REVISADO → CERRADO con seis eventos de ledger MySQL por caso. Se usa un ámbito tenant/sucursal exacto y un segundo tenant sentinela. Autoridades, MFA, comunicación, propietario, seguimiento y postmortem son modelados como parte de la simulación; no son notificaciones, factores reales, investigación humana ni permisos del producto. La acción de ensayo, registro y consumo de pruebas comparten transacción. Las negativas de transición (manifest no verificado, MFA/revisor ausentes, autoridad revocada, P0/P1) se ensayan contra el ledger; no constituyen validación de autorización de acciones productivas. Ninguna acción fuera de la base desechable.

| Runbook | Ejecución concreta y límite |
|---|---|
| RB-01 | Revocación SQL de sesión sintética A por clave exacta, revisión 1 ya inválida, nueva revisión 3, B intacta; rollback de revocación y evento. No se revocan sesiones reales. |
| RB-02 | Aislamiento del recurso A, consulta filtrada por tenant confiable modelado, dos digests distintos y negativa cruzada bilateral. No se ejecuta una caché o endpoint de producción. |
| RB-03 | Cifrado AES-GCM de 1000 eventos sintéticos, modificación de ciphertext/destino/tenant denegados, restauración SQL y comparación de cada secuencia/fecha/hash. No malware ni archivos reales. |
| RB-04 | Segundo restore de 1000 eventos, FK compuesta real rechaza objeto de otro tenant, rollback del restore y ledger; restauración confirmada. No DROP ni reparación de datos reales. |
| RB-05 | Indisponibilidad y recuperación modeladas en tabla sintética, placement dedicado no deriva al compartido; B continúa disponible. No VPS, red externa ni failover real. |

RPO sintético 1 s, RTO local medido hasta lectura de verificación de las filas **antes del commit**, distinto de medición I05 que incluye commit; no se afirma SLA, continuidad productiva ni tiempo de coordinación humana. Verificación posterior por conexión independiente de 30 eventos comprometidos, 30 pruebas consumidas, 2000 filas restauradas y cinco estados terminales. Alteración, truncamiento, reordenamiento, otro tenant, digest final incorrecto y evidencia duplicada deben fallar. Se mantiene el contrato de privacidad: no copiar payloads, secretos o datos reales a logs. No se añade migración productiva ni ruta. 

A/B/C y regresiones reales exigibles; no asignar 9.5/10 por dimensión sin evidencia. Este incremento no valida autoridad independiente, custodia durable ni retención real, no activa los siete pendientes C06, ni permite declarar C07-03 completa. Falta la integración operativa aprobada según catálogo y dependencias, y posteriormente C07-04..08. Sin modificar Maestro, main, SOLQARYN ni producción. Rollback: revertir ocho archivos nuevos y desechar contenedor.
