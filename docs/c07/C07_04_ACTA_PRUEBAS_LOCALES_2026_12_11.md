# C07-04 — Acta de pruebas locales y trazabilidad de riesgos (11-12-2026)

## 1. Autoridad y alcance

CRECISOL exclusivo, repositorio original ID 1450414592 en crecisol-platform/CRECISOL, dev. Se verificaron AGENTS, Skill vigente, MASTER_REFERENCE, PLAN_37_CAPITULOS y estado efectivo C07-03. Autoridad: C07-02 §7 separa C07-04 (pruebas unitarias, contratos, integración .NET/MySQL y Playwright según cambios, TEN según superficie y fixtures) de C07-05/06/07 (auditorías integrales A/B/C) y C07-08 (acta integral). Esta certificación acredita exclusivamente la ejecución de pruebas locales del alcance implementado y contratos/fixtures expresamente previstos; no es aceptación integral de producto, ASVS, pentest, infraestructura, visual humana ni nota comprador.

Base técnica integrada `a2e144c0a74dcbc58bb66a54c3bfbe07f6664efa`. Comparación contra C07-03 técnico c28b1d66ae8daf47e70a2d300e94ccc003bbc17c: 26 archivos, cero eliminaciones, exclusivamente QA, documentación y workflows; cero cambios de producto, esquema o dependencias. Word/PDF Maestro blob fe7aaab60b603f1844e18666e2f99c0ea97e86e9 / 93c8412b2450e85a882b622e7a012477c61c2359, SHA-256 y 1876 elementos históricos verificados por guard real en los POST. C06 mantiene cierre acotado y sus siete obligaciones sin activar: authorization.role.assign, authorization.role.delegate, authorization.role.revoke, privacy.subject.access, privacy.subject.rectify, privacy.subject.erase, privacy.subject.object.

## 2. Entrega y ejecución real

Se consultaron los seis PR, sus SHA PRE/POST y comparación candidato/merge (cero archivos diferentes en los seis). **PRE 15/15 aplicables SUCCESS; POST 15/15 SUCCESS; cero ejecuciones finales pendientes.** Un workflow PRE de I04 (#48845620178) SKIPPED, no PASS. No sumar aserciones solapadas como cobertura independiente.

| Lote | PR | Candidato | Merge dev | PRE SUCCESS | POST SUCCESS | Resultado real |
|---|---|---|---|---|---|---|
| I01 | [#268](https://github.com/crecisol-platform/CRECISOL/pull/268) | `3cc761e7f1e8ba9ec1b6e6dc050db2b4c75e63ad` | `e88b251cc63cb5b574b1f84ba4b3de020c2cec2c` | [#48835664467](https://github.com/crecisol-platform/CRECISOL/actions/runs/48835664467), [#48835664650](https://github.com/crecisol-platform/CRECISOL/actions/runs/48835664650) | [#48835965584](https://github.com/crecisol-platform/CRECISOL/actions/runs/48835965584), [#48835965652](https://github.com/crecisol-platform/CRECISOL/actions/runs/48835965652) | 4.600 aserciones .NET, 687 vectores/1.792 celdas; 42 placement y 89 ofensivos (29+60). |
| I02 | [#269](https://github.com/crecisol-platform/CRECISOL/pull/269) | `01870e69c0ffda7b29413b634bf061862569d805` | `6f11253e64de344ce943b55262928b88f214f332` | [#48839707770](https://github.com/crecisol-platform/CRECISOL/actions/runs/48839707770), [#48839707947](https://github.com/crecisol-platform/CRECISOL/actions/runs/48839707947) | [#48840336699](https://github.com/crecisol-platform/CRECISOL/actions/runs/48840336699), [#48840336938](https://github.com/crecisol-platform/CRECISOL/actions/runs/48840336938) | 67 aserciones HTTP/MySQL; bitácora exacta, 1142/1644, 18+18 migraciones. |
| I03 | [#270](https://github.com/crecisol-platform/CRECISOL/pull/270) | `ccccbb00d113ece05f8d55d7a790d08ff12a1509` | `14d564360675592177170f92843d4ba14a6532a4` | [#48840928107](https://github.com/crecisol-platform/CRECISOL/actions/runs/48840928107), [#48840928835](https://github.com/crecisol-platform/CRECISOL/actions/runs/48840928835) | [#48843804801](https://github.com/crecisol-platform/CRECISOL/actions/runs/48843804801), [#48843804263](https://github.com/crecisol-platform/CRECISOL/actions/runs/48843804263) | 37 perfiles reales (16 positivos, 21 denegados), 131 rutas posibles, harness ausente. |
| I04 | [#271](https://github.com/crecisol-platform/CRECISOL/pull/271) | `8a40b4c2268326a6cd6b98554f24e0a596aea7dd` | `eb6fdfc16abddbfbec6fa5918a4e5288613998a1` | [#48845620056](https://github.com/crecisol-platform/CRECISOL/actions/runs/48845620056), [#48845620088](https://github.com/crecisol-platform/CRECISOL/actions/runs/48845620088), [#48845620039](https://github.com/crecisol-platform/CRECISOL/actions/runs/48845620039), [#48845620288](https://github.com/crecisol-platform/CRECISOL/actions/runs/48845620288), [#48845620051](https://github.com/crecisol-platform/CRECISOL/actions/runs/48845620051) | [#48851791152](https://github.com/crecisol-platform/CRECISOL/actions/runs/48851791152), [#48851791042](https://github.com/crecisol-platform/CRECISOL/actions/runs/48851791042), [#48851791055](https://github.com/crecisol-platform/CRECISOL/actions/runs/48851791055), [#48851791119](https://github.com/crecisol-platform/CRECISOL/actions/runs/48851791119), [#48851791092](https://github.com/crecisol-platform/CRECISOL/actions/runs/48851791092) | 40/40 perfiles Angular/Chromium; 0 axe grave/crítico; 0 px overflow; C05 352 aserciones, 73 Chromium, modales 24+4. |
| I05 | [#272](https://github.com/crecisol-platform/CRECISOL/pull/272) | `a53316a346c61fc3956d8c88f1fd4180b3c26ffd` | `086f370fc2306acf1d89d26cdd63cffaf53cbeae` | [#48852501507](https://github.com/crecisol-platform/CRECISOL/actions/runs/48852501507), [#48852501504](https://github.com/crecisol-platform/CRECISOL/actions/runs/48852501504) | [#48854952608](https://github.com/crecisol-platform/CRECISOL/actions/runs/48854952608), [#48854952557](https://github.com/crecisol-platform/CRECISOL/actions/runs/48854952557) | MySQL real, loopback positivo, dos IPv4 propias no loopback denegadas, limpieza; 35 negativos locales. |
| I06 | [#273](https://github.com/crecisol-platform/CRECISOL/pull/273) | `37522fa48a4f6d09bb6fe68a6b55aa78217320e1` | `a2e144c0a74dcbc58bb66a54c3bfbe07f6664efa` | [#48856437084](https://github.com/crecisol-platform/CRECISOL/actions/runs/48856437084), [#48856437229](https://github.com/crecisol-platform/CRECISOL/actions/runs/48856437229) | [#48856703069](https://github.com/crecisol-platform/CRECISOL/actions/runs/48856703069), [#48856702977](https://github.com/crecisol-platform/CRECISOL/actions/runs/48856702977) | 9/9 perfiles SQL, 360 muestras +45 warmups por ronda, 9 oráculos exactos, p95 máx PRE 13.560 ms/POST 23.804 ms; 30 negativos locales. |

I02 correctivo CRLF conserva bytes crudos y diff/índice; I04 corrigió selector y clasificación de 11 consultas de lectura, todas denegadas, no otorgadas; I05 preservó CRLF histórico; I06 corrigió oráculos de plan tras dos fallos, añadió medición selectiva y prefijo tenant_id verificado. Los fallos previos (I02 #48836780726, I04 #48844849069, I05 #48852303299, I06 #48855613805/#48856088757) permanecen registrados, no PASS. Las ejecuciones definitivas no presentan fallos de producto identificados en los casos efectivamente ejecutados. No se deduce ausencia universal de P0/P1.

### Rendimiento I06, POST #48856702977/job 150236296450

| Volumen y ámbito | p50 ms | p95 ms | Plan registrado |
|---|---:|---:|---|
| 1000 A | 3.944 | 4.342 | PRIMARY/range |
| 1000 B | 5.257 | 5.689 | ix_c07_tenant_quota_expiry/index |
| 1000 plataforma | 3.116 | 3.389 | NONE/ALL (80% elegible, fixture acotado) |
| 10000 A | 22.915 | 23.383 | PRIMARY/range |
| 10000 B | 23.129 | 23.804 | PRIMARY/range |
| 10000 plataforma | 3.032 | 3.181 | ix_c07_platform_quota_expiry/range |
| 10000 A selectivo (157 filas) | 1.509 | 1.553 | índice expiración/range |
| 10000 B selectivo (157 filas) | 6.001 | 6.182 | PRIMARY/range con prefijo tenant_id |
| 10000 plataforma selectivo (167 filas) | 1.134 | 1.163 | índice expiración/range |

Cada p95 <=300 ms, 40 muestras/perfil, cinco warmups/perfil, datos sintéticos, rutinas SQL existentes, comparación exacta de filas dentro de transacción y rollback. No se declara que ALL sea indexado; no representa consultas HTTP, SLA, capacidad productiva ni prueba de todas las lecturas. RPO/RTO de H2 son mediciones distintas.

## 3. Evidencia histórica reutilizada y límites

Se conserva el acta C07-03 y sus pruebas ejecutadas; se consultaron los jobs y marcadores, sin repetir sus baterías ni presentarlos como nuevas ejecuciones. Verificación directa de blobs históricos y actuales de Program.cs de fixture dependiente (1acce68f54ea5422f11240a09cb308f0f3132de4), runbooks (97865d01963d88989971313391455558dbae3d24), recuperación (f4f6f6944e96df2073d3ef0648f794c3cf3147e3) y custodia (18ce426df6a90ea89498848b359a4a899b019046): cuatro coincidencias con matriz I01 y SHA histórico. Producto sin cambios desde C07-03 técnico. Los registros históricos completos conservan sus propios SHA y límites.

| Ref | Evidencia real reutilizada | Alcance |
|---|---|---|
| H1 | [#48785241348](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241348) job 149983790919; C05/C06 POST acta C07-03 | 934 aserciones de producto laboratorio, BOLA/IDOR, MFA, sesión, privacidad, logs y autoridad activa; suites solapadas. |
| H2 | [#48122305127](https://github.com/crecisol-platform/CRECISOL/actions/runs/48122305127) job 147675896731 | 40 checks de recuperación .NET/MySQL, 1000 eventos, RPO sintético 1.000 s y RTO 0.312 s; permisos mínimos; no DR real. |
| H3 | [#48151533119](https://github.com/crecisol-platform/CRECISOL/actions/runs/48151533119) job 147779655186 | 94 checks .NET/MySQL de comercio, contenido y expedientes; 50 intentos/1 efecto, 20 cierres/1 evento. Fixture únicamente. |
| H4 | [#48210795069](https://github.com/crecisol-platform/CRECISOL/actions/runs/48210795069) job 147986198145 | 276 aserciones, cinco runbooks, 30 transiciones, 30 proofs, 2000 filas restauradas. Sintético. |
| H5 | [#48235616221](https://github.com/crecisol-platform/CRECISOL/actions/runs/48235616221) job 148069837565 | 40 positivos/24 negativos, Chromium CSP real, 390/1280; HTTP sintético. |
| H6 | [#48243751265](https://github.com/crecisol-platform/CRECISOL/actions/runs/48243751265) job 148096985684 | 41 aserciones MySQL de fuente bloqueada, revocación, aislamiento y autoridad sintética. |
| H7 | [#48785241277](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241277) jobs 149983790384/149983790362 | 32 HTTP, 26 rechazos antes de TCP, 6 destinos confiables, cero TCP no aprobados; composición HTTP/SMTP aislada. |
| H8 | [#48785241321](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241321) job 149983790697 | 40 Chromium de contexto operador, fotos y respuestas atrasadas. |
| H9 | [#48301546794](https://github.com/crecisol-platform/CRECISOL/actions/runs/48301546794) job 148294854501 | 76 aserciones MySQL/criptografía, custody, hold, disposición, rollback sintéticos. |
| H10 | [#48785241341](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241341) job 149983791584 | 45 aserciones reales de cuota, límite, bulkhead, fallo de señal/rollback, retención. |
| H11 | [#48113672002](https://github.com/crecisol-platform/CRECISOL/actions/runs/48113672002) job 147645182019 y [#48472012988](https://github.com/crecisol-platform/CRECISOL/actions/runs/48472012988) job 148898316642 | Cuota fixture 113 recibos, 9 denegaciones SQL, storage fail-closed; 53 aserciones de admisión, 150 concurrentes, 48 slots. |
| H12 | [#48626232202](https://github.com/crecisol-platform/CRECISOL/actions/runs/48626232202) jobs 149437584214/149437584148 y [#48785241341](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241341) job 149983791204 | 72 perfiles/6781 aserciones de inventario, scan focalizado de historial, npm audit 0 hallazgos reconciliados a lockfile. No SAST universal ni imagen. |

## 4. Reconciliación canónica de alcance y riesgos

Matriz I01 preservada, I01–I06 agregan evidencia posterior. Los estados siguientes son clases de evidencia de pruebas, no dictamen de mitigación universal. Modelo d1370cb4b581869d2abe62d33fdf38e3d8d2215f; 18/18 amenazas, 8 P0 de diseño, dueños y fronteras del diseño intactos. Las rutas de identidad se mantienen en inventario I08 blob dcae838833afead71f81bbb69a71fd2ffcde2a07: 75 C05 base, 52 C06 complementarias controladas, 25 flags; 4 rutas posibles adicionales (branding e intención/prueba/finalización, prueba/finalización mutuamente excluyentes), harness privado no registrado. 131 posibles, máximo 130 simultáneas. No se infiere autoridad por registro.

| Riesgo | Responsable | Alcance canónico | Controles | Evidencia | Límite |
|---|---|---|---|---|---|
| R-P0-01 | Autorización | C07_LOCAL | SEC-03, SEC-06 | I01/I02; H1 | Producto activo y contratos: BOLA/IDOR, ámbito, bitácora. No expedientes futuros. |
| R-P0-02 | Identidad | C07_LOCAL | SEC-03, SEC-07 | H1/H6/H8; I04 | Sesiones, MFA, revocación y separación operador; autoridad incidente de fixture. |
| R-P0-03 | Antifraude | LOCAL_FIXTURE_THEN_DEPENDENT | SEC-10 | H3 | QR y replay de fixture; módulo comercial futuro. |
| R-P0-04 | Integridad comercial | LOCAL_FIXTURE_THEN_DEPENDENT | SEC-10 | H3 | Importe, firma, concurrencia y reembolso de fixture; sin cobros. |
| R-P0-05 | Contenido | LOCAL_FIXTURE_THEN_DEPENDENT | SEC-04, SEC-11 | H3/H5 | Encoding/contrato y CSP real del paquete; CMS futuro. |
| R-P0-06 | Infraestructura | LOCAL_FIXTURE_THEN_DEPENDENT | SEC-09, SEC-03 | I05/H2/H6 | MySQL desechable, principal mínimo de fixture; infraestructura real C24/C35 pendiente. |
| R-P0-07 | Archivos | LOCAL_FIXTURE_THEN_DEPENDENT | SEC-11, SEC-03 | H1/H3 | ACL y enlace de fixture; scanner/CDN/medios reales futuros. |
| R-P0-08 | Continuidad | LOCAL_FIXTURE_THEN_DEPENDENT | SEC-09, SEC-05 | H2/H4 | Restauración y simulacro local; backup externo y DR real futuros. |
| R-09 | Backend | C07_LOCAL | SEC-04, SEC-05 | I01/H1 | Entrada y transporte acotados; no fuzz universal de toda API. |
| R-10 | Transporte | C07_LOCAL | SEC-03, SEC-04 | I01/H5/H7 | CORS/CSRF/SSRF, egress y CSP de superficies ensayadas. |
| R-11 | Auditoría | C07_LOCAL | SEC-06, SEC-07 | I02/H4/H6/H9 | Bitácora activa exacta, cadena y transiciones de fixture. |
| R-12 | Resiliencia | C07_LOCAL | SEC-05 | I06/H10/H11 | Cuotas, saturación, concurrencia, rollback y rendimiento de mantenimiento SQL; sin SLA. |
| R-13 | Frontend | C07_LOCAL | SEC-08 | I04/H8 | Epoch/respuestas tardías, DOM y almacenamiento; revisión humana integral aún exigible. |
| R-14 | SDLC | C07_LOCAL | SEC-02, SEC-13 | H12/I01–I06 | Pines, guard, mutaciones, escaneos focalizados; SAST general e imágenes no acreditados. |
| R-15 | Expedientes | LOCAL_FIXTURE_THEN_DEPENDENT | SEC-12, SEC-11, SEC-06 | H3/H4 | Versiones/timeline/cierre de fixture; UC concretos futuros. |
| R-16 | Privacidad | C07_LOCAL | SEC-08, SEC-06 | H1/H9/I04 | Minimización, privacidad y custodia de alcances activos/fixture; C06 general y DPIA no acreditados. |
| R-17 | Incidentes | C07_LOCAL | SEC-07, SEC-06, SEC-03 | H4/H6/H9 | Revisor/actor, MFA, transiciones y evidencia sintéticos; no autoridad real de incidente. |
| R-18 | Tenancy | C07_LOCAL | SEC-03, SEC-04, SEC-06, SEC-09 | I01/I02/I05/H1 | Placement contractual, error DB de producto, auditoría y red local; DEDICATED operativo no implementado. |

| Control | Evidencia local | Límite |
|---|---|---|
| SEC-01 | I01/I03; H12 | Inventario 131 rutas posibles, 127 identidad, 25 flags y matriz de 18 riesgos. Inventario no es autorización. |
| SEC-02 | H12; guards I01–I06 | Escaneo focalizado y lockfile, pines y mutaciones; auditoría general SAST/imágenes pendiente C07-06. |
| SEC-03 | I01/I02/H1/H6 | Producto activo, contratos y autoridad sintética, sin DEDICATED operativo. |
| SEC-04 | I01/H1/H5/H7 | Transporte .NET, composición HTTP, egress y CSP; alcance local. |
| SEC-05 | I06/H10/H11 | Cuota producto y fixtures, concurrencia, mantenimiento SQL medido. |
| SEC-06 | I02/H6/H9 | Bitácora exacta, cadena de custodia y autoridad fixture. |
| SEC-07 | H4/H6 | Cinco runbooks, 276 aserciones y autoridad sintética. |
| SEC-08 | I04/H1/H8/H9 | Playwright real sobre Angular, privacidad y contexto; revisión visual humana integral C07-07. |
| SEC-09 | I05/H2 | MySQL8.4 local, recuperación autenticada, no VPS/TLS/backups externos. |
| SEC-10 | H3 | Contrato comercial de fixture; pago/QR/reembolso reales diferidos. |
| SEC-11 | H3/H5 | Contenido y ACL de fixture, CSP real; scanner/CDN no activados. |
| SEC-12 | H3/H4 | Contratos de expedientes/incident fixture; UC-019..035 no activados. |
| SEC-13 | I01–I06; H1/H10/H12 | Pruebas locales ejecutadas, acta trazable; auditorías A/B/C integrales y rúbrica comprador pendientes. |

### 25 requisitos canónicos (traza, no certificación individual integral)
- C07-REQ-001: SEC-01, SEC-13.
- C07-REQ-002: SEC-02, SEC-13.
- C07-REQ-003: SEC-03, SEC-04.
- C07-REQ-004: SEC-04.
- C07-REQ-005: SEC-09.
- C07-REQ-006: SEC-05, SEC-09.
- C07-REQ-007: SEC-10.
- C07-REQ-008: SEC-11.
- C07-REQ-009: SEC-06, SEC-07.
- C07-REQ-010: SEC-08.
- C07-P0-001: SEC-03, SEC-12.
- C07-P0-002: SEC-03.
- C07-P0-003: SEC-10.
- C07-P0-004: SEC-10.
- C07-P0-005: SEC-04, SEC-11.
- C07-P0-006: SEC-09.
- C07-P0-007: SEC-11.
- C07-P0-008: SEC-09.
- C07-X-001: SEC-01, SEC-13.
- C07-X-002: SEC-08.
- C07-X-003: SEC-04, SEC-05, SEC-11.
- C07-X-004: SEC-06, SEC-08.
- C07-X-005: SEC-02, SEC-04, SEC-13.
- C07-X-006: SEC-03, SEC-04, SEC-06, SEC-13.
- C07-X-007: SEC-12.

### 28 criterios transversales
- TEN-001: H1 + I01: BOLA/IDOR de producto y contratos; no futuros casos.
- TEN-002: H1: mutación y sesiones ajenas denegadas.
- TEN-008: H1 + I02: lectura/exportación ajena denegadas.
- TEN-009: I02: invariancia exacta de las ocho columnas y denegaciones SQL/trigger.
- TEN-010: H1 + I02: metadatos de plataforma y exportación indebida denegados.
- TEN-021: H2/H3/H4: datos sintéticos, fixture; no exportador real.
- TEN-032: I01: 42 placement + 89 contratos ofensivos, sin conexión DEDICATED real; H1 no es prueba de DEDICATED.
- COM-T01: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T02: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T03: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T04: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T05: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T06: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T07: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T08: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T09: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T10: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T11: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T12: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T13: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T14: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T15: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T16: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T17: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- COM-T18: DEPENDENT_PENDING: conservar criterio canónico, ejecutar en módulo autorizado; no PASS comercial.
- D-00: H1/I01: contexto backend activo; futuras operaciones pendientes.
- D-01: I01: contrato SHARED/DEDICATED; sin DSN real.
- D-02: H1/I02: separación operador/datos privados activa; sin permiso global implícito.

### 17 UC
- UC-019: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-020: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-021: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-022: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-023: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-024: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-025: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-026: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-027: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-028: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-029: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-030: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-031: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-032: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-033: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-034: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.
- UC-035: DEPENDENT_PENDING; H3/H4 contratos transversales, no ejecución del UC real.

## 5. Revisión A/B/C de cierre de la microfase de pruebas

Se mantiene el precedente explícito C07-03 §5: cobertura binaria de diez comprobaciones obligatorias por A/B/C del alcance de esta microfase (cada una 1 o NO-GO; sin compensación), no puntuación comercial por porcentaje de CI. La evidencia anterior y los registros exactos de GitHub se revisaron; no se afirma ejecución nueva de pruebas históricas ni de las auditorías integrales siguientes.

| A — función y trazabilidad | Evidencia | Resultado |
|---|---|---|
| 1 Identidad/autoridad/Maestro | Repo 1450414592, dev, guard real POST | 1/1 |
| 2 Grupos, controles, criterios y UC preservados | 25/13/28/17, §4 | 1/1 |
| 3 Inventario y amenazas | I03/H12, 131 rutas, 18 riesgos, §4 | 1/1 |
| 4 Transporte y contratos | I01 4600+42+89, H7 | 1/1 |
| 5 Integración producto activa | I02/I04/H1, .NET/HTTP/MySQL y Chromium | 1/1 |
| 6 Cuota y concurrencia | H10/H11/I06 | 1/1 |
| 7 Runbooks y recuperación | H2/H4 | 1/1 |
| 8 Contratos futuros delimitados | H3, 18 COM-T y 17 UC conservados | 1/1 |
| 9 Evidencia histórica preservada | 4 blobs históricos comparados, acta C07-03, H1–H12 | 1/1 |
| 10 Integraciones y fallos trazados | 6 PR, PRE/POST 15/15 aplicables, 0 diferencias, historial no reescrito | 1/1 |

| B — seguridad del ensayo local | Evidencia | Resultado |
|---|---|---|
| 1 BOLA/IDOR, ámbito y denegación | I01/H1 | 1/1 |
| 2 MFA/revocación y autoridad | H1/H6/H8; incidentes solo fixture | 1/1 |
| 3 JSON, tipos, límites, CSRF/CORS | I01 | 1/1 |
| 4 SSRF/egress, CSP/encoding | H3/H5/H7, I04 | 1/1 |
| 5 Saturación/fallo cerrado | H10/H11/I06 | 1/1 |
| 6 Bitácora íntegra, SQL/trigger | I02 exacto | 1/1 |
| 7 Custodia, revisor y rollback | H4/H6/H9 | 1/1 |
| 8 Privacidad y respuestas tardías | H1/H8/I04 | 1/1 |
| 9 Recuperación, replay, archivos y comercio de fixture | H2/H3/H4/I05 | 1/1 |
| 10 Frontera de autoridad y entrega | 7 obligaciones C06 no activadas, H12 focalizado y delta sin producto | 1/1 |

| C — arquitectura y calidad de pruebas locales | Evidencia | Resultado |
|---|---|---|
| 1 Capas y delta acotado | 26 paths QA/docs/workflows, cero producto o eliminaciones | 1/1 |
| 2 .NET10 real | I01/I02/I03, compilaciones y ensayos reales | 1/1 |
| 3 Node24/Angular22 reales | I04/C03/C05 PRE/POST | 1/1 |
| 4 MySQL8.4 real y limpieza | I02/I05/I06, H2/H3/H4/H6/H9 | 1/1 |
| 5 UX automatizada aplicable a C07-04 | I04 40/40, axe/teclado/reflow, 73 regresiones, modales 24+4; no inspección humana | 1/1 |
| 6 Rendimiento y continuidad medidos | I06 nueve perfiles; H2 1000 eventos/RPO/RTO | 1/1 |
| 7 Planes, rollback y aislamiento | I06, índices reales y filas exactas; I02/I05 | 1/1 |
| 8 Control de dependencias y preservación en alcance | H12 focalizado, hashes exactos y guard; no SAST general | 1/1 |
| 9 Ejecuciones y mutaciones negativas | PRE/POST 15/15, I01–I06 oráculos negativos y fallos preservados | 1/1 |
| 10 Reversibilidad y etapa | QA/doc/CI únicamente, rollback por revert, no despliegue ni cambios de producto | 1/1 |

**A/B/C: 10/10 comprobaciones obligatorias de pruebas locales cada una.** El umbral 9.5/10 de cobertura local se cumple sin promedio. No son seis calificaciones de comprador ni garantía de calidad global. Se mantienen explícitamente las revisiones integrales funcional, seguridad (SAST general, imagen y cobertura aplicable) y arquitectura/rendimiento/UX (incluida revisión visual humana de jerarquía, copy, error y cancelación) en C07-05/06/07. Ninguna obligación pendiente se reclasifica PASS o N/A para cerrar el capítulo. No se declara recomendación de compra integral; el mínimo de 9.5/10 en cada una de las seis dimensiones de comprador sigue siendo gate C07-08 y no está puntuado. No se atribuye una conexión DEDICATED, cobro, scanner, DR externo, autorización general C06 ni infraestructura real a estos ensayos.

## 6. Decisión de continuidad

C07-04 CERTIFICADA exclusivamente en el alcance de pruebas locales definido en C07-02 §7, sobre base técnica indicada y resultados finales verificables. C07: 4/8 (50%); C07-05 habilitada solo tras publicar el registro de estado. C07-06/07/08 pendientes, C07 global NO CERTIFICADO; C08–C37 bloqueados. Las auditorías integrales aún no se ejecutan ni certifican por esta acta. No cambios a Maestro, SOLQARYN, main, producción, permisos ni producto. Rollback documental mediante revert de este registro/acta; no afecta código, evidencias históricas ni datos.
