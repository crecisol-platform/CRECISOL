# C07-02 · Diseño técnico de ciberseguridad y respuesta a incidentes

**Estado:** diseño candidato, no implementación ni habilitación de operaciones.  
**Base:** dev `e0cd9a0aa6c18d292e2a0dd2a434e11723b9e49f`, PR #227; C07-01 certificada y C07-02 habilitada.  
**Fuentes:** [Maestro aprobado](../MASTER_REFERENCE.md), [C07-01 fuente](C07_01_FUENTE_CANONICA.json), [matriz](C07_01_MATRIZ_REQUISITOS.json), [controles SEC](C07_02_DISENO_CONTROLES.json), [amenazas, límites y runbooks](C07_02_MODELO_AMENAZAS_INCIDENTES.json). Referencias de código existentes fijadas por blob en la matriz. Sin consulta/instalación de skills externas. ASVS 5.0.0 es la referencia citada por el Maestro, no una certificación externa obtenida. Se preserva el Word/PDF.

## 1. Decisiones y alcance

1. Monolito modular existente: Angular 22 standalone/signals, .NET 10 Domain/Application/Infrastructure/API y MySQL 8.4. C07 añade diseño de seguridad transversal; no extrae microservicios ni cambia dependencias.
2. Denegación por defecto y P0/P1 bloqueantes. La excepción C06→C07 no exime seguridad; las siete obligaciones generales C06 permanecen cerradas/no activadas. No activar ninguna ruta, grant, feature flag ni usuario nuevo en C07-02.
3. Los controles locales de seguridad serán candidatos de C07-03, condicionados a autoridad y dependencias reales. Pagos/QR, CMS, medios, seguimiento universal e infraestructura posterior solo tendrán contratos y fixtures sintéticos dentro del alcance de C07; no se implementan sus módulos de negocio ni se simula su disponibilidad productiva. Si la dependencia es esencial y falta, NO-GO de la operación afectada. No clasificar deuda como N/A para obtener una nota.
4. Los 13 controles SEC trazan los 25 grupos, 28 criterios transversales y 8 amenazas P0. La matriz de 18 amenazas es de diseño, no un hallazgo de penetración. Cada severidad residual se estima después de ensayos; las hipótesis P1 se validan antes de cierre. El código existente de referencia no constituye prueba de un control nuevo.

## 2. Capas y límites de confianza

```
Browser Angular (untrusted UI; session epoch; no authority)
  -> Ingress/API (verified host, bounded parse, neutral output)
      -> Application (use cases, context resolution, authorize every action)
          -> Domain (pure state machine, invariants, decisions)
          -> Infrastructure (scoped MySQL, quota, evidence, clock, crypto ports)
              -> SHARED or DEDICATED via protected backend placement
              -> append-only scoped events + encrypted evidence
      -> response projection (no-store private, minimum DTO)
QA: synthetic only, isolated tenants A/B, no external network/production.
```

Diez fronteras TB-01..10 en el modelo; siete actores y once activos. La autoridad deriva de sesión/membresía/actor/acción/recurso/sucursal verificables. En login no hay selector de empresas. No confiar en host/headers aportados por el cliente ni DSN desde navegador. Fallo DEDICATED: rechazo neutral, nunca consultar SHARED ni otra DB. SuperAdmin: consola de operación, acceso privado excepcional bajo política C06 vigente, motivo y step-up. No hay herencia de autoridad de un reporte.

## 3. Contratos propuestos (no rutas nuevas)

| Puerto conceptual | Entrada de confianza | Resultado y restricciones |
|---|---|---|
| SecurityContextResolver | contexto servidor, sesión y operación registrada | ámbito inmutable; resolución ambigua/revocada deniega |
| SecurityInputPolicy | operación y cuerpo acotado | DTO tipado y allowlist; rechazar ambigüedad, exceso, claves inesperadas |
| QuotaReservation | ámbito verificado, clase de acción, reloj DB | reserva atómica, ventana y decisión; fallo del almacén sin fallback abierto |
| IncidentTransitionPolicy | caso, actor, versión, prueba MFA, evidencia y aprobación cuando procede | decisión pura; ninguna transición sin autoridad externa comprobada |
| IncidentRepository | contexto verificado + CAS + idempotencia | transición y evento de éxito atómicos; denegación no muta caso |
| EvidenceRepository | ámbito, clasificación, referencia opaca, hash y retención | manifiesto cifrado/autorizado; ninguna URL/DSN/PII en proyección de log |
| SecurityEventProjection | consulta autorizada y filtros acotados | DTO cerrado, paginación estable, no existencia ajena, no datos secretos |
| RestoreVerification | manifiesto sintético y destino aislado | integridad y métricas; fallo de verificación no permite recuperación |

Nombres de puertos son decisiones de diseño, no APIs existentes. C07-03 debe inspeccionar interfaces y reutilizar composición real antes de crear nuevos tipos. Domain no depende de HTTP, MySQL, Angular, reloj global ni crypto concreta. Application verifica autoridad actual y orquesta; Infrastructure implementa persistencia, claves, hora UTC y transacciones; API aplica transporte y proyección; frontend solo consume DTO. Toda transición denegada o cancelada deja estado sin cambios. Auditorías de fallo son registros mínimos separados, no eventos de éxito falsos.

### Seguridad de entrada, salida y disponibilidad

Validar tamaño antes de leer cuerpo, tipos/rangos, UTF-8, duplicados, esquema y lista permitida. Límites nuevos propuestos: máximo 16 KiB para comandos de seguridad salvo excepción de diseño documentada con prueba; máximo 50 elementos por página de nuevas consultas de seguridad; sin cambiar contratos históricos automáticamente. Solo consultas parametrizadas; no construir SQL/URL a partir de texto libre. Para SSRF, egress cerrado y fixtures loopback/simulador, sin destinos reales. Validación de origen exacto y CSRF para transporte de cookie; no CORS wildcard ni credenciales cruzadas. CSP para scripts nuevos sin unsafe-inline, verificar compatibilidad Angular y servir configuración por servidor. Neutralizar errores, no cachear datos privados ni transportar secretos en logs. Cache pública, si aplica, depende exclusivamente de contexto público verificado; nunca reutilizar datos privados entre sesiones.

La cuota existente C05 usa almacenamiento separado y contador persistido (MySqlOperationalIdentityFlow.Reserve); validar su alcance antes de reutilizar. Objetivo de fixture: dos tenants, 50 solicitudes concurrentes, límite sintético 10 por ventana/tenant; decisiones exactas, sin starvation cruzada, falla de almacén deniega. No es límite de producción. Alertas con códigos cerrados, ámbito, hora, señal deduplicada y sin identidad/token en texto libre; mantener los límites de alerta y retención parametrizados.

## 4. Persistencia conceptual y transacciones

No se crea migración en esta microtarea. Propuesta para C07-03, sujeta a verificación con tablas C04/C05/C06 existentes:

| Entidad | Claves y restricciones | Operación |
|---|---|---|
| IncidentCase (tenant) | (tenant_id, incident_id), FK de tenant y actor/membresía del mismo tenant; estado cerrado y version positiva | INSERT inicial; UPDATE solo con CAS y transición autorizada |
| PlatformIncidentCase | incident_id y FK operador de plataforma; sin FK polimórfica ni tenant nulo ambiguo | aislado de consultas tenant; sin acceso privado por defecto |
| IncidentTransition | (ámbito, incident_id, sequence), FK del mismo ámbito, actor, revisión, motivo cerrado, hora DB | append-only; único sequence y versión, no UPDATE/DELETE runtime |
| EvidenceManifest | (ámbito, incident_id, evidence_id), hash, clasificación, referencia opaca, retención/hold | append-only de manifestaciones; cargas cifradas fuera de logs; lectura explícita autorizada |
| SecuritySignal | ámbito, tipo cerrado, ventana, fingerprint HMAC, contador/revisión | deduplicación y límites; sin payload sensible ni actor arbitrario |
| CommandReceipt | ámbito, operación, idempotency_key_digest, canonical_intent_digest, resultado mínimo | unicidad; conflicto por contenido distinto, replay no repite efecto |

Mantener entidades tenant y plataforma físicamente o lógicamente separadas con FK/constraints verificables; no usar tenant NULL como bypass. Separar principals de lectura, escritura de transición, evidencia y auditoría; no conceder DDL ni UPDATE/DELETE de eventos a runtime. Cualquier proceso de retención futuro requiere autorización específica y prueba contra holds, no borrado universal. Transacción: resolver contexto; bloquear caso/revisiones necesarias; revalidar autoridad, MFA, aprobación ligada a hash/versión, estado y scope; CAS; insertar evento y recibo exactamente una vez; commit; proyección mínima. Fallo/timeout revierte todo. Si la autorización está en otra unidad de persistencia y no se puede revalidar con garantías, denegar: no declarar atomicidad distribuida inexistente. Reloj DB UTC; valores opacos, jamás secretos en auditoría. Índices candidatos por ámbito+estado+hora+id y por idempotencia; exigir EXPLAIN y límites con volumen sintético. Sin migración hasta C07-03, revisar reversibilidad y preservar historial.

## 5. Incidentes y procedimientos

Estados del modelo: RECEIVED → TRIAGED → CONTAINED → INVESTIGATED → RECOVERED → REVIEWED → CLOSED. No salto, retroceso ni reapertura terminal; reaparición implica caso vinculado. Los comandos de transición requieren contexto verificado, versión, acción, recibo y evidencia. Contención, recuperación y cierre requieren revisor distinto, MFA fresco, motivo, aprobación ligada al ámbito/versión y autorización revalidada. Las categorías ACT-04/05 son responsabilidades propuestas, no roles concedidos. Si falta autoridad normativa, el modelo queda aislado. Reporte existente con prueba sigue siendo reporte, no concesión de privilegios. Cierre requiere recuperación/integridad probadas, postmortem y ausencia de P0/P1 abiertos en el alcance; riesgo residual y acciones con dueño.

Cinco runbooks del Maestro, con disparador, clasificación, contención, preservación, investigación, comunicación, recuperación, cierre y prueba negativa: credenciales comprometidas, fuga tenant, ransomware, corrupción DB y caída VPS. Ensayos exclusivamente con datos ficticios y simulación; no ejecutar malware, escaneo externo, revocaciones reales ni restauración sobre datos del cliente. Comunicaciones reales/plazos legales dependen de C23 y autorización. Objetivo de recuperación propuesto para fixture de 1.000 eventos: RPO ≤60 s y RTO ≤120 s medidos, sin inferir SLA. Verificar cifrado, checksum y destino distinto; nunca conexión productiva. El riesgo P0 no mitigado bloquea el alcance aplicable.

## 6. UX y criterio de compra

Los estados de sesión, denegación, espera, confirmación y recuperación deben ser comprensibles en español, reutilizar componentes institucionales, diseño responsive, foco, teclado, lector de pantalla y mensajes neutrales. Confirmar operaciones críticas con motivo y contexto sin mostrar datos ajenos; cancelar no muta. Prohibir toast de éxito antes de commit. Deshabilitar acciones durante envío, pero idempotencia siempre en backend. Limpiar cachés/estado local al cambio de sesión; descartar respuestas viejas por epoch. Hallazgo de revisión de diseño: `identity-api.service.ts` reportIncident actualmente llama clear() después de await; incluir caso de respuesta tardía tras nueva sesión antes de afirmar problema real o corregir en C07-03. No se declara vulnerabilidad confirmada.

Aceptación visual en fases con producto: escritorio 1280 px, móvil 390 px, sin desbordes ni pérdida de foco, navegación por teclado, axe sin incidencias graves/críticas, verificación humana de jerarquía, copy, estados de error y acción cancelada. No atribuir capturas o resultados aún no ejecutados. Para consultas nuevas, página ≤50, no N+1, medir p50/p95 y planes de ejecución con 1.000/10.000 eventos sintéticos y dos tenants; objetivo inicial p95 ≤300 ms en entorno de prueba documentado, no promesa de producción. Si excede, investigar y justificar antes de certificación. Para controles de seguridad no se compensa una fuga con rendimiento ni diseño atractivo.

**Rúbrica comprador (petición del propietario):** seguridad/privacidad; funcionalidad/UX; rendimiento/accesibilidad; continuidad/recuperación; mantenibilidad/trazabilidad; integridad comercial/soporte. Cada dimensión ≥9.5/10 con evidencia pertinente y sin P0/P1, sin fugas, sin pruebas requeridas omitidas. No promediar un fallo crítico. El juicio hipotético «sí lo compraría» solo procede sobre producto ejecutable, requisitos cumplidos, pruebas y riesgo residual conocido; no expresa una compra real. Hoy: NO RECOMENDADO TODAVÍA para compra del sistema completo, porque estamos en diseño y hay obligaciones pendientes. El diseño puede aprobarse independientemente de la compra del producto.

## 7. Plan de prueba y frontera de fases

- C07-03: implementar por paquetes SEC, comenzar con políticas puras y ensayos sintéticos; revisar superficie existente C05/C06 antes de añadir adaptadores; no anticipar capítulos futuros. Toda nueva ruta requiere catálogo, autorización backend, proyección, tests y revisión. Ingresos no autorizados siguen desactivados. Mantener una sola microfase activa.
- C07-04: pruebas unitarias, contratos, integración MySQL .NET y Playwright según cambios; test fixture A/B, realms, roles, CORS/CSRF/SSRF/encoding, límites, concurrencia, replay, revocación, rollback, bitácora, cuota, recuperación. Ejecutar 7 TEN según superficie, conservar 18 COM-T para módulos dependientes; justificar N/A con razón verificable y no convertir pendiente en PASS. UC-019..035 permanecen enlazados al contrato transversal hasta vincular las operaciones canónicas concretas, sin ejecutar sus módulos futuros.
- C07-05/06/07: auditorías integrales A funcional, B seguridad y C arquitectura/rendimiento/UX con evidencia real; C07-08 acta. Nada de seguridad productiva o cumplimiento ASVS sin verificación. No abrir C08.

## 8. Gate documental de C07-02

| Dimensión | Controles obligatorios de diseño |
|---|---|
| A · Función/trazabilidad | 25 grupos y 28 criterios íntegros, 13 controles; 8 P0, 5 runbooks, 17 UC referenciados; referencias canónicas y positivas/negativas |
| B · Seguridad | 10 fronteras, actores/activos/STRIDE, 18 riesgos con propietario, residuales sin afirmar, siete obligaciones C06 intactas, estado y aprobaciones sin bypass, mutaciones documentales rechazadas |
| C · Arquitectura/calidad | referencias exactas por blob, delta de cinco archivos nuevos, modelo por capas, límites/rollback, criterio de comprador no anticipado, sin cambios runtime |

Mínimo 9.5/10 por dimensión. La rúbrica de esta microtarea mide cobertura de controles obligatorios de diseño: 10/10 solamente si se cumplen todos los aplicables y se revisa coherencia del diseño, NO-GO ante incumplimiento; no se asigna nota de seguridad runtime. Se ejecutan tres auditorías Python de diseño y sus casos negativos. Compilación de Angular/.NET, MySQL y visual/rendimiento de producto: N/A **solo para C07-02** porque no hay cambio de ejecución, esquema ni interfaz; pendientes en fases aplicables. No instalar herramientas adicionales. Rollback: revertir los cinco archivos de diseño/auditoría por PR, sin tocar producto, C07-01 ni Maestro. SOLQARYN, main, VPS y producción intactos.
