# C07-04 I06 — rendimiento de mantenimiento de cuotas

## Alcance

Base dev 086f370fc2306acf1d89d26cdd63cffaf53cbeae (I05, PR #272; PRE/POST 2/2). SEC-05/SEC-13, R-12. Complementa la evidencia C07-03 I19 de cuota, bulkheads, señales, concurrencia y permisos reales. No repite la batería operativa histórica ni cambia el producto. Mide las dos rutinas SQL de mantenimiento local opcional ya existentes; no confundir con consultas paginadas de producto, latencia HTTP, rendimiento concurrente de producción ni SLA.

## Ensayo y criterio

Se extraen cuatro CREATE TABLE originales de migraciones fijadas por blob y se instala sin modificar la operación SQL existente fijada por blob. Imagen MySQL 8.4 fijada por digest, contenedor desechable sin red, puerto, bind mount ni privilegio añadido; socket Unix exclusivo, credenciales efímeras, definer bloqueado. Dos tenants y ámbito plataforma, 1000 y 10000 contadores por ámbito, 20 señales protegidas, mezcla de registros recientes y expirados. Se ejecutan seis perfiles, cada uno con 5 warmups y 40 muestras de tiempo SQL de la llamada real bajo el principal de mantenimiento (240 mediciones, 30 warmups), cada llamada en una transacción revertida. Se exige p95 <=300 ms (objetivo local propuesto), p50 y máximo reportados, exactamente 500 filas afectadas por llamada. EXPLAIN FORMAT=JSON de la sentencia DELETE real con parámetros sustituidos por valores sintéticos seguros, se registra clave realmente seleccionada y acceso; no atribuir un índice disponible como seleccionado.

Antes de cada serie, un oráculo Python independiente calcula las 500 filas exactas elegibles por antigüedad, ámbito y ausencia de señal. Una llamada adicional dentro de transacción bajo root del fixture permite comparar el contenido exacto de los tres conjuntos antes de rollback: ningún otro ámbito, señal ni fila reciente puede desaparecer. Tras esa prueba y cada serie medida se comprueba igualdad byte a byte del snapshot original. El principal de medición conserva únicamente el rol existente de ejecución. No se modifican privilegios de producto ni rutinas; el root temporal sirve solo para preparar e inspeccionar el fixture. No se declara aislamiento transaccional en producción, rendimiento de lecturas, todas las obligaciones de SEC-05/13 ni certificación integral.

## Evidencia local y publicación

Recuperación y refuerzo del banco local: Python compilado con py_compile, self-test aprobado de 19 casos hostiles rechazados (oráculo de latencia, plan, escala, ámbito, filas eliminadas y rollback); hash SHA-256 del ejecutor f4542961b9ea6ba0ee2d9b2d399d264306470f03e2e387dc94621a62d4985afd, 17484 bytes. YAML y tres bloques bash -n verificados localmente. No Docker/MySQL disponible localmente; no se atribuyen resultados reales al self-test. CI exige delta exacto, guard del Maestro, seis marcadores distintos, marcador global, fuentes/índice/worktree invariantes y limpieza. PRE/POST y revisión de logs antes de cierre I06.

Tres adiciones QA/doc/CI, sin producto, datos reales, dependencias nuevas, permisos de GitHub, infraestructura, Maestro, main ni SOLQARYN. Rollback: revertir el lote y destruir exclusivamente su fixture. El rendimiento de otras superficies se evalúa con evidencia pertinente, no extrapolada de este ensayo.
