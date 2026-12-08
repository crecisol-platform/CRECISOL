# C07-03 I03 — aislamiento de respuesta tardía de reporte de incidente

Estado: correctivo candidato; no certificación de C07-03. Base de contenido I02 `52de06f0a74c5f8b42b7b02ee99adbd2dd7b9ff4`; integrar solamente sobre su árbol validado en dev.

## Defecto e impacto

En los servicios de identidad tenant y plataforma, reportIncident limpiaba incondicionalmente el contexto local al recibir HTTP 202. Si durante la espera se completaba otro login, restauración o rotación, la respuesta anterior podía borrar la sesión nueva. Además la respuesta neutral de reporte de plataforma podía actualizar el temporizador local con encabezados de sesión que no acreditaban autenticación actual. Es un defecto de aislamiento temporal del estado cliente, no prueba de escalamiento ni revocación de servidor.

Cambio exacto:
- Tenant captura revisión, contexto de delegación, CSRF, estado y challenge antes del envío; clear solo si todos siguen iguales.
- Plataforma captura revisión, CSRF, estado y challenge; clear solo si todos siguen iguales. La ruta incidents/report no renueva ventana local.
- Los dos servicios conservan el mismo endpoint, token, método, transporte, política de error y revocación real en backend. Ninguna nueva ruta, permiso, persistencia, dato personal, dependencia o acceso al otro realm.
- La comparación no otorga autoridad al cliente; en caso de revocación real, el servidor sigue denegando cada solicitud. El 202 neutral no prueba una revocación específica.

## Prueba

Diez casos Playwright sobre servicios Angular reales en el navegador, HTTP simulado y datos sintéticos: tenant/plataforma × (misma sesión, respuesta después de rotación, nueva autenticación, fallo HTTP, reporte anónimo seguido de login). La prueba utiliza el API de depuración de Angular únicamente en el navegador de desarrollo, no agrega hooks ni código de test al producto. La compilación Angular de producción y el historial de seguridad C05/C06 deben aprobarse; no se presenta el mock como evidencia de autoridad real, MFA real, persistencia o funcionamiento del producto completo. No se cambia apariencia ni se otorgan notas de UX sin evidencia.

## Gate y rollback

Calidad mínima 9.5/10 por dimensión, no compensable. Integración condicionada a alcance, compilación, pruebas Playwright, regresiones de los capítulos afectados y ausencia de P0/P1. No se debilitan los auditores históricos: si requieren enrutamiento de sucesor, se debe verificar el cambio exacto y conservar sus pruebas e invariantes. Revertir el PR restaura los métodos anteriores, sin cambio de base de datos. Se mantienen los siete pendientes generales de C06, el Maestro y SOLQARYN intactos. La evaluación de compra integral permanece pendiente.

Se amplía el delta a ocho archivos exactos: se añade únicamente la adaptación acotada del auditor C06-11 y una nota histórica de continuidad; el auditor I03 compara ambas modificaciones contra el árbol I02 aprobado, y los controles funcionales históricos se conservan.
