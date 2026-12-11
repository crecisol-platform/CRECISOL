# C07-04 I05 — frontera TCP MySQL desechable

## Alcance y trazabilidad

Base dev `eb6fdfc16abddbfbec6fa5918a4e5288613998a1` (PR #271). SEC-09 / R-P0-06 / C07-REQ-005: configuración y aislamiento de un único contenedor de prueba. Complementa la evidencia histórica SEC-09 de I05 de C07-03, run 48122305127/job 147675896731: 40 comprobaciones reales .NET/MySQL, 1000 eventos recuperados, RPO sintético 1.000 s y RTO local 0.312 s; no se repite la restauración ni se presenta como SLA. Los permisos mínimos ya se ejercitaron en aquel fixture; no se atribuye autenticación SQL a la prueba TCP nueva.

## Ejecución

Python estándar, sin dependencias nuevas. Solo runner ubuntu-24.04 de GitHub hospedado; Docker mediante socket local explícito, imagen MySQL 8.4 con el digest ya usado por la recuperación y la cuota, nombre/etiqueta exclusivos, contraseña efímera por entorno, sin bind mounts, privilegios añadidos ni datos reales. Publica exclusivamente un puerto efímero IPv4 loopback; confirma metadata efectiva antes y después. Reconoce saludo de protocolo MySQL 8.4 antes y después de los negativos; únicamente IP IPv4 asignadas al propio runner, mismo puerto, ninguna dirección suministrada por el usuario, escaneo de red ajena ni puerto de otro servicio. Exige al menos una dirección no loopback, conexión rechazada o timeout explícitos; recursos agotados, permisos, rutas inexistentes y éxito no acreditan denegación. Elimina solo su ID exacto, comprueba ausencia del contenedor y denegación posterior del puerto. No imprime IP, puerto, contraseña o inspect.

## Preflight local y gate

Python: py_compile y self-test ejecutados sobre el runner SHA-256 `51aa478ae25a71bd19d302512b606ef3780121d4932bf5548c09fcf553a9e051`: 19 metadata inseguras, 8 saludos inválidos y 8 falsas denegaciones rechazados; tres controles TCP reales de loopback (listener positivo, saludo sintético y puerto reservado no escuchando). YAML analizado y tres bloques bash -n aprobados. Docker y MySQL no disponibles localmente; la ejecución del contenedor queda pendiente de CI. El workflow exige las tres adiciones exactas, guard del Maestro, marcadores reales, fuentes/índice/worktree invariantes. Preparación paralela sobre árbol I04 ya integrado y PRE aprobado; no fusionar I05 antes de acreditar POST I04 y PRE I05.

## Límites y reversión

No prueba exposición desde otro host, IPv6 remota, TLS, privilegios SQL de producción, red dedicada, backups externos o endurecimiento de VPS. Las obligaciones de C24/C35 y las siete de C06 continúan vigentes; el riesgo de exposición en infraestructura real no se declara resuelto. No se toca producto, esquema, permisos de plataforma, datos, Maestro, main ni SOLQARYN; rollback de las tres adiciones y limpieza del fixture. No se certifica C07-04 por este lote ni se asigna nota comprador.
