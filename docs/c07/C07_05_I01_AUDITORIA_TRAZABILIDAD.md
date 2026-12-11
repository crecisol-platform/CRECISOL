# C07-05 I01 — Auditoría A: fuente, evidencia y neutralidad GET

**Estado: NO CERTIFICADA.** Base dev `dfb8b22093346df49e63fc362b274c62c0caf7bf`, repositorio crecisol-platform/CRECISOL ID 1450414592. C07-04 certificada exclusivamente en pruebas locales; C07-05 es la única microfase habilitada. Verificados los cinco workflows posteriores al registro documental C07-04: [#48857789942](https://github.com/crecisol-platform/CRECISOL/actions/runs/48857789942), [#48857790319](https://github.com/crecisol-platform/CRECISOL/actions/runs/48857790319), [#48857790094](https://github.com/crecisol-platform/CRECISOL/actions/runs/48857790094), [#48857790105](https://github.com/crecisol-platform/CRECISOL/actions/runs/48857790105), [#48857790024](https://github.com/crecisol-platform/CRECISOL/actions/runs/48857790024), todos SUCCESS. No se repiten estas baterías.

## 1. Revisión independiente de la fuente

Se consultaron AGENTS, Skill vigente, MASTER_REFERENCE, PLAN_37_CAPITULOS, registro de migración y estado oficial. Comparación real de dev con la base: idéntica. Lectura independiente de C07-01/C07-02/C07-04: los 99 índices 1972..2070 se asignan exactamente una vez a los 25 requisitos; 25 enlaces recíprocos requisito/control (con múltiples controles posibles), 13 SEC, 18 riesgos enlazados a activos/fronteras/actores, 28 criterios con texto e índices idénticos, 5 runbooks y 17 UC preservados. El grafo de requisitos se comprobó por código contra los JSON obtenidos de GitHub. Las siete obligaciones generales C06 conservan closed_not_activated; 18 COM-T y 17 UC no se promueven a aceptación. Los pines y el guard reproducible se vuelven a verificar en el workflow específico.

## 2. Evidencia directa consultada

**20/20** marcadores de la matriz histórica I01: se comprobó la existencia de cada run bajo el SHA exacto con event push, conclusión completed/success, job success y línea de salida PASS sin contar el texto de los comandos. Se agrupan por job para evitar ejecuciones repetidas. El localizador no es por sí solo una prueba de cumplimiento de todos los criterios de una fila; se preservan niveles y límites de la matriz.

| ID de evidencia | SHA | Run | Job | Marcador exacto de referencia |
|---|---|---|---:|---|
| inventory | `0a7629ea42e2da455538e4e69bfb283215f18a9d` | [#48626232202](https://github.com/crecisol-platform/CRECISOL/actions/runs/48626232202) | 149437584214 | PASS C07-03 I08: 72 actual ASP.NET registration profiles, 6781 route assertions |
| history | `0a7629ea42e2da455538e4e69bfb283215f18a9d` | [#48626232202](https://github.com/crecisol-platform/CRECISOL/actions/runs/48626232202) | 149437584148 | PASS I18 reachable object scan: no configured high-confidence shape findings |
| deps | `c28b1d66ae8daf47e70a2d300e94ccc003bbc17c` | [#48785241341](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241341) | 149983791204 | PASS I18 advisory details: 0 findings reconciled to lockfile |
| tenant_read | `c28b1d66ae8daf47e70a2d300e94ccc003bbc17c` | [#48785241348](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241348) | 149983790919 | PASS C06-10 actual owner retains correct private access |
| tenant_negative | `c28b1d66ae8daf47e70a2d300e94ccc003bbc17c` | [#48785241348](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241348) | 149983790919 | PASS C06-10 tenant-wide approver cannot read member-owned private case |
| tenant_mutation | `c28b1d66ae8daf47e70a2d300e94ccc003bbc17c` | [#48785241348](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241348) | 149983790919 | PASS C06-10 foreign pending applicant state and revision unchanged |
| tenant_sessions | `c28b1d66ae8daf47e70a2d300e94ccc003bbc17c` | [#48785241348](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241348) | 149983790919 | PASS C06-10 both targeted real fixture rows remain active |
| audit_read | `c28b1d66ae8daf47e70a2d300e94ccc003bbc17c` | [#48785241348](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241348) | 149983790919 | PASS TEN-008: tenant A session cannot read security history in tenant B |
| audit_write | `c28b1d66ae8daf47e70a2d300e94ccc003bbc17c` | [#48785241348](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241348) | 149983790919 | PASS TEN-009: forged audit scope leaves tenant B history unchanged |
| audit_export | `c28b1d66ae8daf47e70a2d300e94ccc003bbc17c` | [#48785241348](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241348) | 149983790919 | PASS C06-09 audit rejects caller-controlled scope or export |
| audit_metadata | `c28b1d66ae8daf47e70a2d300e94ccc003bbc17c` | [#48785241348](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241348) | 149983790919 | PASS TEN-010: a tenant session cannot read platform audit-monitor metadata |
| quota | `c28b1d66ae8daf47e70a2d300e94ccc003bbc17c` | [#48785241341](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241341) | 149983791584 | PASS C07 I19 runtime: 45 assertions |
| custody | `e4985732d4195ed546587ebe1111f701f4e8a72f` | [#48301546794](https://github.com/crecisol-platform/CRECISOL/actions/runs/48301546794) | 148294854501 | PASS C07 I15: 76 real MySQL and cryptographic assertions |
| runbooks | `e1c5e2c084a23ea07c1e9c8d05db6a6891ac54ce` | [#48210795069](https://github.com/crecisol-platform/CRECISOL/actions/runs/48210795069) | 147986198145 | PASS C07-03 I09: 276 .NET/MySQL assertions |
| restore | `fe578b2bda74f4371ee5e22a1cd78f0295864f5a` | [#48122305127](https://github.com/crecisol-platform/CRECISOL/actions/runs/48122305127) | 147675896731 | PASS C07-03 I05: 40 real .NET/MySQL fixture checks |
| dependent | `520a8a2807c849628395596ffdd1a0f064c4a3aa` | [#48151533119](https://github.com/crecisol-platform/CRECISOL/actions/runs/48151533119) | 147779655186 | PASS C07-03 I07: 94 real .NET/MySQL checks |
| integrated | `c28b1d66ae8daf47e70a2d300e94ccc003bbc17c` | [#48785241348](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241348) | 149983790919 | PASS C05 operational integrated assertions=934 |
| sha1 | `c28b1d66ae8daf47e70a2d300e94ccc003bbc17c` | [#48785241405](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241405) | 149983791475 | PASS C05 SHA1 rekey on MySQL8.4: three operators, thirty unique backups, replay denied |
| dedicated_denial | `c28b1d66ae8daf47e70a2d300e94ccc003bbc17c` | [#48785241348](https://github.com/crecisol-platform/CRECISOL/actions/runs/48785241348) | 149983790919 | PASS database permission failure denies login |
| transport | `808583797bb25d67cfdab6677b43519d687d3d34` | [#48142939112](https://github.com/crecisol-platform/CRECISOL/actions/runs/48142939112) | 147749201685 | PASS C07-03 I06: |

**6/6** marcadores principales POSTMERGE C07-04 revisados nuevamente por SHA, run, job y salida real:
| Referencia | SHA | Run | Job | Resultado delimitado |
|---|---|---|---:|---|
| I01 | e88b251cc63cb5b574b1f84ba4b3de020c2cec2c | [#48835965584](https://github.com/crecisol-platform/CRECISOL/actions/runs/48835965584) | 150162687762 | 4600 .NET, 687 vectores/1792 celdas; contrato aislado |
| I02 | 6f11253e64de344ce943b55262928b88f214f332 | [#48840336938](https://github.com/crecisol-platform/CRECISOL/actions/runs/48840336938) | 150178260168 | TEN-009 exact foreign audit boundary complete |
| I03 | 14d564360675592177170f92843d4ba14a6532a4 | [#48843804263](https://github.com/crecisol-platform/CRECISOL/actions/runs/48843804263) | 150190586437 | 16 registros, 21 denegaciones de arranque, 131 rutas posibles; GET harness ausente |
| I04 | eb6fdfc16abddbfbec6fa5918a4e5288613998a1 | [#48851791152](https://github.com/crecisol-platform/CRECISOL/actions/runs/48851791152) | 150218886654 | 40 perfiles Angular/Chromium, HTTP sintético |
| I05 | 086f370fc2306acf1d89d26cdd63cffaf53cbeae | [#48854952557](https://github.com/crecisol-platform/CRECISOL/actions/runs/48854952557) | 150230088004 | MySQL desechable, frontera TCP propia y limpieza |
| I06 | a2e144c0a74dcbc58bb66a54c3bfbe07f6664efa | [#48856702977](https://github.com/crecisol-platform/CRECISOL/actions/runs/48856702977) | 150236296450 | Marcador de 6 perfiles densos/240 muestras; acta C07-04 conserva adicionalmente 3 selectivos/120 muestras, no se suman rondas como cobertura independiente |

**GET-H**, hallazgo de trazabilidad recuperado: PR #151, SHA `f7144dcdff088cd8fbb3f0cd71d5abf57813ee73`, [#43740669572](https://github.com/crecisol-platform/CRECISOL/actions/runs/43740669572) job 132892898484 SUCCESS. Marcadores reales: `PASS C05-02 neutral intake: Real loopback HTTP GET + MySQL permits only owned B1 resource after MFA`; `PASS C05-02 neutral intake: HTTP denies foreign tenant, actor owner, branch and resource identifiers`; `PASS C05-02 neutral intake: MFA-bound tenant B session cannot read known private resource ID in A`. Ocho archivos de harness, ruta, caso de uso, adaptador MySQL y DDL comparados entre SHA histórico y dev, ocho blobs idénticos (ver GET_PINS del auditor). El test es real .NET/MySQL de fixture, no registro de producto ni nueva ejecución.

## 3. Revisión por requisito

La tabla enlaza los requisitos canónicos, sus controles de diseño y evidencia positiva/negativa revisada. LOCAL significa evidencia local de un alcance, no PASS integral. FIXTURE significa dependencia o modelo aislado; PARCIAL conserva limitaciones. No se asigna nota comprador por conteo de requisitos.

| Requisito | Controles | Clase | Evidencia | Resultado/criterios ejercitados | Límite |
|---|---|---|---|---|---|
| C07-REQ-001 | SEC-01, SEC-13 | TRAZA | inventory; I03 | Inventario y grafo de 99 fragmentos exactos; arranques válidos e inválidos. | Inventario no otorga autoridad. |
| C07-REQ-002 | SEC-02, SEC-13 | PARCIAL | history; deps; I01-I06 | Guard, pines, dependencias focalizadas y mutaciones de entrega. | SAST general e imágenes en auditoría B; no ausencia universal de vulnerabilidades. |
| C07-REQ-003 | SEC-03, SEC-04 | PARCIAL | tenant_read; tenant_negative; I01; GET-H | POST activo propio y denegaciones por ámbito; GET aislado histórico y contrato placement. | GET neutro exacto pendiente de I01; DEDICATED contractual. |
| C07-REQ-004 | SEC-04 | LOCAL | transport; integrated; I01 | Entradas válidas, corpus .NET de tipos/JSON/límites; casos negativos. | No cobertura universal de toda API ni nuevas rutas de negocio. |
| C07-REQ-005 | SEC-09 | FIXTURE | restore; I05 | MySQL local mínimo, conexión positiva loopback y no loopback denegada. | C24/C35: SSH, panel, TLS, red y backup externo no probados. |
| C07-REQ-006 | SEC-05, SEC-09 | LOCAL + FIXTURE | quota; restore; I06 | Cuota real, restauración y mediciones de laboratorio; fallo cerrado y rollback. | No SLA, DR externo o rendimiento HTTP. |
| C07-REQ-007 | SEC-10 | FIXTURE | dependent | Importe/recibo correctos; replay, concurrencia y manipulación rechazados. | Pago, QR y reembolso reales diferidos. |
| C07-REQ-008 | SEC-11 | FIXTURE | dependent; integrated | ACL y enlace de fixture; actor/tenant ajeno, expiración, scanner no disponible. | Scanner/CDN/media y caché de negocio no activados. |
| C07-REQ-009 | SEC-06, SEC-07 | FIXTURE | runbooks; custody | Cinco runbooks y cadena de evidencia; saltos/alteración y cierre inválido. | Sin autoridad normativa de incidente real ni comunicaciones externas. |
| C07-REQ-010 | SEC-08 | PARCIAL | integrated; custody; I04 | Privacidad de alcances activos, datos mínimos y custodia sintética. | C06 general no activado; DPIA y tratamiento real futuros. |
| C07-P0-001 | SEC-03, SEC-12 | PARCIAL | tenant_read; tenant_negative; I01; I02; GET-H | Acceso propio y aislamiento; POST producto y GET de harness diferenciados. | Neutralidad exacta GET pendiente; futuros expedientes no ejecutados. |
| C07-P0-002 | SEC-03 | LOCAL | integrated; sha1; tenant_sessions | MFA, recuperación y sesiones propias; operación no autorizada denegada. | Sin privilegio implícito de SuperAdmin ni incidente real. |
| C07-P0-003 | SEC-10 | FIXTURE | dependent | Canje válido una vez, repetición o cambio de tenant rechazado. | QR operativo diferido. |
| C07-P0-004 | SEC-10 | FIXTURE | dependent | Importe y firma de fixture; moneda/importe alterados y duplicado rechazados. | PSP y liquidación real diferidos. |
| C07-P0-005 | SEC-04, SEC-11 | FIXTURE | dependent; I04 | Contenido/encoding de fixture y CSP real del paquete. | CMS futuro, no permiso de HTML libre. |
| C07-P0-006 | SEC-09 | FIXTURE | restore; I05 | Red local/principal y denegación de puerto publicado fuera de loopback propio. | No otro host, TLS, VPS ni red DEDICATED. |
| C07-P0-007 | SEC-11 | FIXTURE | dependent | Enlace y ACL válidos; copia, revocación y expiración rechazadas. | Servicio real de medios diferido. |
| C07-P0-008 | SEC-09 | FIXTURE | restore; runbooks | Recuperación aislada; alteración, clave y destino inválidos rechazados. | RPO/RTO locales, no DR de VPS. |
| C07-X-001 | SEC-01, SEC-13 | TRAZA | inventory; I01-I06 | Fuente preservada y evidencia exacta de pruebas locales. | A/B/C integrales y acta C07-08 pendientes. |
| C07-X-002 | SEC-08 | PARCIAL | integrated; I04 | 40 perfiles compilados, foco, teclado, reflow y privacidad; respuestas tardías. | Revisión humana, lector y cancelación integral en C. |
| C07-X-003 | SEC-04, SEC-05, SEC-11 | LOCAL + FIXTURE | transport; quota; dependent; I01; I06 | Entrada/transportes acotados, cuota y contratos de contenido. | Antifraude/scanner reales no implementados. |
| C07-X-004 | SEC-06, SEC-08 | LOCAL + FIXTURE | audit_write; custody; restore; I02 | Bitácora exacta, restricciones SQL y custodia/restauración sintéticas. | No disposición general ni autoridad incidente real. |
| C07-X-005 | SEC-02, SEC-04, SEC-13 | PARCIAL | transport; dependent; I01-I06 | Pruebas positivas/negativas por SHA y correcciones verificadas. | Cobertura integral B/C y juicio comprador pendientes. |
| C07-X-006 | SEC-03, SEC-04, SEC-06, SEC-13 | PARCIAL | tenant_negative; audit_export; dedicated_denial; I01; I02 | Matrices de rol/placement, denegaciones y rollback exacto. | TEN-032 no es prueba de conexión; no sustituir GET por POST. |
| C07-X-007 | SEC-12 | FIXTURE | dependent; runbooks | Versión, timeline, aprobación y carrera de cierre sintéticos. | 17 UC dependientes, no ejecutados como módulos reales. |

## 4. Hallazgos de auditoría y correctivo

- A-01 / TEN-001: el Maestro dice GET de recurso B desde A sin cuerpo ni existencia privada. La ruta activa POST /api/v1/identity/private/read tiene pruebas de producto; la ruta GET /api/v1/private/cases/{resourceId} no se registra en Program.cs y dispone de GET-H (nombres A/B invertidos en el fixture). No son intercambiables. El oráculo histórico IsNotFoundAsync verifica 404, no-store y ausencia de la cadena synthetic-b-owner-case, no longitud cero del cuerpo. No se confirma defecto de producto. Nuevo runner aditivo usa Kestrel real, API, módulo, caso de uso, host resolver y protector de token reales con catálogo/almacén sintéticos; controles positivos independientes de ambos recursos existentes, 11 denegaciones 404 con cuerpo vacío, 503 neutro, tres positivos, shape público idéntico, conteo de 7 lecturas y distinción entre dos denegaciones de recurso ajeno y una inexistente. No prueba de temporización, conexión MySQL nueva, MFA ni autorización SQL con el almacén simulado. Complementa, no sustituye, GET-H. Compilación y ejecución real pendientes.
- A-02 / TEN-021: el frontend contiene ruta pública demostraciones y consola de operador de identidad, no se acredita por ese hecho una vista de demos de SuperAdmin. Los fixtures usan datos sintéticos, no demuestran la superficie concreta. Conservar como criterio pendiente de la superficie dependiente; localizar evidencia o justificar ausencia en el cierre A, sin activar módulo futuro.
- A-03 / TEN-032: 42 placement y 89 contratos ofensivos reales de .NET, no conexión DEDICATED operativa. Un fallo de permisos SQL en login tampoco demuestra fallback de DSN. Preservar contrato y obligación dependiente, no asignar PASS operativo.
- A-04 / SEC-02, SEC-08 y SEC-13: conservar SAST/imagen, revisión humana, lector de pantalla y rendimiento de otras superficies en auditorías aplicables B/C. No resolver carencias mediante cambio de clasificación de riesgo, N/A automático ni reducción del umbral 9.5/10.

## 5. Pruebas y alcance de entrega

Preflight local real: py_compile y self-test de Python, 16/16 mutaciones de grafo rechazadas en fixture sintético; SHA-256 c959d1cb5b61f1223a381231d2a7c9fed7607f334b33f8ed6666f474402585c2. C# inventario estático de 15 escenarios y XML de proyecto comprobados, SHA-256 Program.cs a931eded0ece50431395a37b674e396dd29672de398ab2fbda0f04d2703a5a7e; no .NET disponible en entorno local. YAML analizado y tres bloques bash -n aprobados. CI focalizada exige actual grafo y pines, guard Maestro, compilación real con advertencias como errores y los 15 perfiles de transporte Kestrel. No repite suites anteriores.

Exactamente cinco adiciones QA/doc/CI, sin producto, esquema, permisos, dependencias nuevas, datos reales, cambios de estado, Maestro, main, SOLQARYN ni despliegue. No atribuir a la prueba sintética autoridad efectiva. Rollback por revert de este lote. I01 no certifica C07-05; se mantiene una sola microfase activa.
