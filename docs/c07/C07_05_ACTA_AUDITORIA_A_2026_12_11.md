# C07-05 — Expediente de cierre de Auditoría A (11-12-2026)

**DICTAMEN TÉCNICO FAVORABLE A LA CERTIFICACIÓN C07-05 EN SU ALCANCE DE AUDITORÍA A.** El gate técnico I02 quedó completo 6/6 POSTMERGE. La publicación del expediente y actualización del registro vigente materializan el cierre; hasta entonces no se habilita C07-06. Este expediente corresponde únicamente a la auditoría integral A de producto/requisitos del capítulo 07. No es auditoría integral B/C del capítulo ni certificación del producto entero.

## 1. Autoridad y límites

Repositorio original ID 1450414592, crecisol-platform/CRECISOL, dev. Se consultaron AGENTS, Skill oficial, MASTER_REFERENCE, registro de migración, plan de 37 capítulos, estado vigente y diseño C07-02 §7. C07-04 certificada en su alcance de pruebas locales; cinco capítulos íntegros; C07 4/8 antes del cierre. Maestro Word blob fe7aaab60b603f1844e18666e2f99c0ea97e86e9 SHA-256 ea5afc89e74915a9b18b9753ddb832f4be8e5d00f5e66b0f008e02e03476444c; PDF blob 93c8412b2450e85a882b622e7a012477c61c2359. El guard real de I01 confirmó Word/PDF y 1876 elementos históricos. El índice 2064 exige mapa de rutas/componentes y fuente (2 párrafos sustantivos/2 tablas originales, 20 filas); el índice 2063 condiciona siete TEN a superficies disponibles, documentando ausencia verificable sin convertir obligación futura en PASS.

## 2. Evidencia técnica real

| Lote | Evidencia | Resultado y alcance |
|---|---|---|
| I01 PR #274 | PRE #48861210101 job 150252296449 y foundation #48861209725, 2/2 SUCCESS; candidato adf2f03f38986fbc2185ccc7661e9424e9fecdfb | .NET10 sin error/advertencia; 3 positivos + 12 negativos Kestrel con almacén sintético; 16 mutaciones del grafo rechazadas, 99 párrafos, 25 requisitos, 13 SEC, 18 riesgos, 28 criterios, 17 UC, 5 runbooks. |
| I01 fallo histórico | POST #48861464984 job 150253212292 | Falló el guard HEAD^2 tras squash 4d91ec0f; no se ejecutó el runtime posterior; no se contabiliza PASS. |
| I01 PR #275 | PRE #48861715359 job 150254097803 y foundation #48861715390; POST #48861981924 job 150255059984 y foundation #48861982030; dev 485b4d7fd251e334910912427fbcc07bbb3e3dc6 | 2/2 PRE y 2/2 POST SUCCESS, prueba 15/15, 16/16 negativas, build sin errores/advertencias; árbol correctivo idéntico a c56d440213f0dd1d4fd8ea0a303d910808dc5edb. |
| I02 PR #276 | PRE ejecutado #48862980675 job 150258617129 SHA 82cef0c31ed0d83e1e3e5f10d324ec4b1fb677ee | 3 builds sin errores/advertencias; HTTP real loopback, MFA y MySQL8.4 desechable, cinco marcadores nuevos TEN-001. |
| I02 historial de CI | #48862841008 omitido por regla histórica de rama; #48862980306 falló por modificar workflow C05; #48862980295 cancelado | No PASS. Se restauró exactamente el blob 7a280fda99d0c19fff3722d4d4df910150e6f1ee del workflow C05; guard SHA1 intacto. |
| I02 candidato final | 0c5e22c2733c0823645702ecc7888bfa65977f36, diferencia con candidato probado exclusivamente restauración del workflow histórico | Dos archivos de pruebas (blobs 862819f9defd9b7e06d79ee60895d435f410fd2d y b397d3c01a25d9a20e599550ea026e62f12278ce), idénticos al PRE real. 5/5 PRE aplicables SUCCESS: foundation #48863585948, SHA1 #48863586156, C05-02 #48863586087, C03 #48863585952 y C05 #48863585974. Integrado-neutral #48863585831 omitido por regla restaurada; no se contabiliza como PASS. |


### I02 integrado y POSTMERGE

PR #276 fusionado por merge en dev `52ba58fcafb0e09be4f8d4268ae9ed9b514277ae`. Comparación con candidato final `0c5e22c2733c0823645702ecc7888bfa65977f36`: cero archivos diferentes. Delta acumulado de C07-05 desde `dfb8b22093346df49e63fc362b274c62c0caf7bf`: siete archivos técnicos (cinco adiciones y dos cambios de pruebas); cero cambios de producto, migraciones y operaciones de base de datos. Desde C07-03 técnico, 34 archivos y cero eliminaciones o cambios en frontend/src, backend/src, database/migrations u operations. POSTMERGE específico #48869226550 job 150280883811 SUCCESS: tres compilaciones .NET sin errores ni advertencias y los cinco marcadores TEN-001 reales repetidos en el mismo proceso MFA/MySQL/Kestrel; no es nueva cobertura independiente de los mismos casos. El workflow C05 histórico conserva su blob original.

| Workflow POSTMERGE | Run | Resultado al revisar |
|---|---|---|
| CRECISOL C05 integrated neutral HTTP MySQL8.4 A-B-C | [#48869226550](https://github.com/crecisol-platform/CRECISOL/actions/runs/48869226550) | SUCCESS |
| CRECISOL C03-10 integral A-B-C chapter gate | [#48869226590](https://github.com/crecisol-platform/CRECISOL/actions/runs/48869226590) | SUCCESS |
| CRECISOL C05 SHA1 only cutover security A-B-C MySQL | [#48869226601](https://github.com/crecisol-platform/CRECISOL/actions/runs/48869226601) | SUCCESS |
| C05 operational identity Angular API MySQL | [#48869226642](https://github.com/crecisol-platform/CRECISOL/actions/runs/48869226642) | SUCCESS |
| CRECISOL foundation check | [#48869226643](https://github.com/crecisol-platform/CRECISOL/actions/runs/48869226643) | SUCCESS |
| CRECISOL C05-02 neutral registration real HTTP/MySQL8.4 A-B-C | [#48869226834](https://github.com/crecisol-platform/CRECISOL/actions/runs/48869226834) | SUCCESS |

**6/6 SUCCESS; cero pendientes y cero fallos en el candidato integrado.** Última regresión C05: job 150280884455 operational SUCCESS, guard Maestro Word/PDF y 1876 elementos históricos verificado, marcador de salida `PASS C05 operational integrated assertions=352; A/B/C evidence is limited to executed cases; no production certification`; job 150280885194 regressions SUCCESS, 73 Chromium aprobados y 62 compilaciones exitosas. Se verificaron directamente ambos jobs y sus logs. Los runs omitidos, cancelados o fallidos de candidatos anteriores se conservan como historia, no PASS. Gate técnico de regresiones satisfecho.

Los 20/20 localizadores históricos, 6/6 marcadores POST principales C07-04 y 5/5 regresiones documentales de C07-04 se reexaminaron directamente en I01 sin repetir suites. La nueva evidencia I02 supera el defecto del oráculo histórico GET (404 y ausencia de una cadena no garantizaban cuerpo vacío). La ruta aislada usa la composición Kestrel existente, sesión MFA real del fixture, principal SQL EXECUTE-only y procedimiento protegido; los cinco marcadores comprueban:

1. Fila ajena existente y selector ausente verificados por conteo SQL parametrizado.
2. GET de recurso ajeno y ausente: 404, cero bytes, sin Content-Type, cuatro cabeceras privadas exactas.
3. Host ajeno correcto para el recurso, bearer de otro tenant: misma denegación.
4. Bearer canónico no emitido: denegación sobre recurso propio existente.
5. Fila/ausencia y lectura propia preservadas después de negativas.

No se registra esa ruta en Program.cs; no se certifica como API operativa ni prueba de canal lateral temporal. La evidencia anterior de Kestrel con store sintético se conserva como prueba de transporte separada.

## 3. Mapa funcional de rutas, componentes y requisitos

Mapa reproducible [C07_05_MAPA_COMPONENTES.json](C07_05_MAPA_COMPONENTES.json), blob 9df82b96abdf403f9d5098d51934738029ddc865, incluye 131 rutas posibles (127 POST de identidad, cuatro de composición, 130 máximo simultáneas por exclusión prueba/finalización), 25 flags y GET del harness separado. Se vincula cada fila a componentes, controles y riesgos del inventario; 13 controles enlazan los 25 requisitos, 18 riesgos canónicos, 28 criterios y 17 UC. No se otorga autoridad por registrar una ruta. Se verificaron 72/72 blobs contra el candidato final mediante lectura independiente de GitHub; una huella de panel mal transcrita se corrigió y reconsultó. Verificador [qa/c07_05_map_verify.mjs](../../qa/c07_05_map_verify.mjs) blob cdc66947bed7a8a3764c0a53e77a3ca80455c0cc: mismas funciones puras ejecutadas contra JSON real y 21/21 mutaciones rechazadas; Node 22.16.0 local: node --check aprobado sobre bytes con Git blob idéntico y SHA-256 d2d13162b754e3fe2dcf38680c3e0ea512e1a1a4a24327c24bcd67f041d71248. Se corrigió además el localizador histórico de composición: I08 run 48204665658/job 147965397462, salida real 72 perfiles/6781 aserciones; I03 run 48843804263/job 150190586437, 16 registros/21 denegaciones. Se comprobó el mapa publicado con 17 comprobaciones independientes adicionales, preservando íntegro su grafo. El CLI reproduce verificación Git read-only sobre ref exacto y baseline fijo; no se ejecutó el CLI completo localmente porque no hay checkout (DNS no resuelve GitHub); no atribuir ejecución completa a node --check. Las comprobaciones reales de blobs y grafo se hicieron vía conector y JS.

**Comprobación local adicional del CLI (11-12-2026):** sobre una copia exacta del ejecutor (Git blob cdc66947bed7a8a3764c0a53e77a3ca80455c0cc; SHA-256 d2d13162b754e3fe2dcf38680c3e0ea512e1a1a4a24327c24bcd67f041d71248), Node 22.16.0 y Git real en repositorio sintético desechable, seis casos de invocación aprobados: grafo válido con 21 mutaciones internas rechazadas; ref inválida; baseline declarado distinto; ruta con segmento `..`; deriva de blob real; alteración de autoridad de ruta. El adaptador local traduce exclusivamente el SHA histórico fijo de CRECISOL al commit base sintético; no se publica ni se emplea para la verificación real del repositorio. El primer adaptador Python agotó su timeout de 20 s, se sustituyó por un adaptador shell mínimo y la prueba completa terminó 6/6; se preserva el límite de evidencia. No es ejecución del CLI sobre checkout de CRECISOL ni prueba de producto; los 72 blobs reales se comprobaron por separado vía GitHub y el árbol integrado es idéntico al candidato.

## 4. Criterios TEN y dependencias: dictamen A delimitado

| Criterio | Evidencia / aplicabilidad | Límite |
|---|---|---|
| TEN-001 | GET de laboratorio MFA/MySQL I02 y transporte I01, más POST privado de identidad probado en C06-10 | GET no activo en producto; futura operación debe repetir aceptación con su autoridad real. |
| TEN-002 | C06-10 job 149983790919: 57 operaciones/228 celdas, estado preservado, solicitante B conocido y dos sesiones reales intactas; todas rutas identidad POST; universo de composición sin PATCH/DELETE | No se declara que PATCH/DELETE de futuros expedientes hayan sido ensayados. |
| TEN-008 | H1/C07-04 I02: lectura y exportación ajenas denegadas | Ámbito de bitácora de identidad local. |
| TEN-009 | C07-04 I02 job 150178260168: ocho columnas exactas, tres denegaciones HTTP, SQL 1142 y triggers 1644, B intacta | Bitácora laboratorio; no administración maliciosa fuera de los controles. |
| TEN-010 | H1/C07-04 I02: metadatos de plataforma no expuestos a tenant | No módulos futuros SuperAdmin. |
| TEN-021 | NO APLICA a la superficie actual por ausencia verificable: app.routes.ts solo ruta pública de demos, public-information.model.ts afirma centro planificado sin simuladores; c05-navigation.model.ts cinco secciones operador sin demos | Obligación futura de interfaz SuperAdmin permanece; no se promueve fixture a cumplimiento. |
| TEN-032 | Contrato de selección placement, 42/89 contratos; ResolveCurrentTenantStorage solo metadata, sin DI/HTTP/conexión dedicada | No APLICA conexión DEDICATED operativa en superficie actual, obligación futura intacta. No afirmar fallback real probado. |

18 COM-T y 17 UC permanecen pendientes de módulos correspondientes; siete obligaciones generales C06 conservan closed_not_activated. SEC-02 SAST general e imagen/configuración pendientes de auditoría B, revisión visual humana y demás exigibles en C. No se compensan dimensiones ni se atribuye certificado a C07 completo.

## 5. Rúbrica de alcance de la auditoría A y gate de cierre

Se conserva el precedente de diez comprobaciones obligatorias por A/B/C del alcance específico de microfase; no es puntuación de comprador del sistema. Revisiones de este expediente:

- A: (1) identidad repo y dev; (2) fuente Word/PDF; (3) 99 índices/25 requisitos; (4) 13 controles/18 riesgos; (5) 131 rutas/25 flags; (6) 72 componentes/pines; (7) 28 criterios/17 UC; (8) 20+6 evidencias reconciliadas; (9) cobertura TEN delimitada; (10) acta, estado y SHA final. Los diez controles cuentan con evidencia en el expediente técnico, incluido SHA integrado y acta preparada; la efectividad del décimo depende de publicar el expediente y el registro vigente.
- B del expediente: (1) no autoridad por registro; (2) separación GET harness/POST activo; (3) neutralidad exacta; (4) token no emitido; (5) tenant ajeno; (6) preservación SQL; (7) C06 siete obligaciones; (8) comercio/UC futuros; (9) 21 mutaciones del mapa y 16 del grafo; (10) guard histórico preservado y regresión final. No equivale a auditoría adversarial B integral del capítulo.
- C del expediente: (1) separación frontend/backend/database; (2) sin delta de producto; (3) .NET real; (4) MySQL8.4 real; (5) Kestrel real; (6) pines por SHA; (7) sintaxis local Node/JS real; (8) código de prueba reversible; (9) historial de errores/omisiones; (10) verificación de integración exacta final. La integración exacta de I02 y las seis regresiones POSTMERGE se verificaron, sin alterar producto.

Resultado de la revisión técnica del expediente: diez comprobaciones A, diez B y diez C satisfechas en el alcance local documentado, sujeto exclusivamente a publicación y verificación de su estado efectivo. No son evaluaciones integrales B/C del capítulo ni calificaciones de comprador; no se asignan las seis notas de comprador hasta C07-08 con evidencia integral. Ninguna dimensión se compensa. El alcance del lote final se limita a pruebas, mapa y acta; ningún cambio a código runtime, esquema, Maestro, main, SOLQARYN, pagos o producción. Rollback de I02 por revert de dos archivos de prueba; rollback del expediente por revert de adiciones de QA/docs y eventual registro de estado. El workflow histórico conserva su blob original.

**Decisión técnica de cierre:** C07-05 reúne los requisitos de certificación de auditoría integral A, limitada a producto/requisitos y pruebas locales disponibles, sin P0/P1 pendientes identificados en ese alcance. PRE I02 5/5 aplicables y POST 6/6, 0 diferencias candidato/merge. La certificación será efectiva al integrar este expediente y actualizar el encabezado de estado. C07 5/8 (62.5%) y C07-06 habilitada únicamente después de ese acto; C07-07/08 pendientes, C08–C37 bloqueados. No se certifica el sistema integral, no hay recomendación de compra global y se conservan todos los límites de la sección 4.
