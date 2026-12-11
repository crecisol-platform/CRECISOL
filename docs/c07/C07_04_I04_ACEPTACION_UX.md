# C07-04 I04 — aceptación UX de identidad compilada

## Alcance y trazabilidad

- Base dev: 14d564360675592177170f92843d4ba14a6532a4 (I03, PR #270; PRE y POST 2/2). SEC-08, R-13 y R-16 del diseño C07-02; no equivale a aceptación comercial integral ni a habilitar derechos generales pendientes de C06.
- Se reutiliza evidencia C05 ya aprobada del SHA técnico c28b1d66ae8daf47e70a2d300e94ccc003bbc17c, run 48785241422: job 149983791035 con 24 pruebas Chromium y job 149983791487 con 4 pruebas profundas de foco, reflow, privacidad, teclado, colores forzados y movimiento reducido. Jobs A y B también aprobados; no se repite su batería de modales.
- Nueva cobertura: frontend Angular 22 compilado en modo producción, seis vistas públicas de cuenta, seis áreas autenticadas de cuenta, acceso de operador, cinco áreas autenticadas de operador y dos desafíos MFA: 20 estados distintos, a 390 y 1280 px, 40 perfiles. No se inyecta estado Angular por consola.
- Se verifican navegación y ausencia de la otra superficie de identidad, encabezado único, ancho excedente máximo 2 px, enlace de salto con Enter y conservación de URL, marca oficial cargada, lecturas sintéticas de perfil/dispositivos en ambas áreas, cero infracciones axe críticas/graves WCAG 2/2.1 A/AA, ausencia de credenciales sintéticas en HTML/texto/inputs/storage y ausencia de peticiones externas o mutaciones inesperadas, excepciones JS y violaciones CSP de uso legítimo.

## Ejecución y límites

El runner sirve el paquete real de frontend exclusivamente en loopback, sin base de datos ni backend real. HTTP simulado por contexto Chromium, recibos sintéticos separados por realm, operaciones cerradas y rechazo de todo lo no permitido. No se confunde renderizado de una sesión simulada con prueba de autenticación, autorización o almacenamiento real. No se usan datos personales, secretos ni servicios externos. No se acredita revisión visual humana, lector de pantalla real, todos los estados de todos los diálogos, ni ausencia universal de defectos WCAG. La matriz de evidencias de privacidad, seguridad y UX mantiene esos límites.

Antes de publicar: Node 22.16 local, node --check y self-test reales: 20 estados únicos, nueve solicitudes rechazadas del fixture y cinco mutaciones de métricas/privacidad rechazadas. SHA-256 del runner local: 01f7c961344a528af11236485ab98ec2f457e1911c5b042789ebf84786966337. YAML analizado y bash -n en cada bloque run. No están instalados Angular/Chromium/Node 24 en el entorno local: build y 40 perfiles de navegador pendientes de CI; no declararlos ejecutados por el preflight.

## Gate y reversibilidad

Tres adiciones: runner, este documento y workflow. El workflow exige delta exacto, Maestro íntegro, fuentes versionadas y cambios del índice invariantes, preflight Node 24.15, tipos/build reales, Chromium y los 40 marcadores distintos por perfil con marcador global. La colección de fallos no permite éxito parcial. No se modifican producto, dependencias, permisos, DB, configuraciones ni despliegue. Revertir las tres adiciones si procede. PRE/POST y revisión de los resultados antes del cierre técnico de I04; C07-04 no certificada por este lote, ni se asigna una nota comprador.
