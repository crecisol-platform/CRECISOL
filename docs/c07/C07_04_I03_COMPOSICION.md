# C07-04 I03 — Composición real e inventario de rutas (SEC-01)

## Alcance
Base dev: 6f11253e64de344ce943b55262928b88f214f332 (I02, PR #269). Pruebas de la microfase vigente, sin cambios de producto, permisos, esquema, servicios ni configuración productiva.

Se conserva la evidencia histórica del inventario I08 (0a7629ea42e2da455538e4e69bfb283215f18a9d): 72 perfiles, 6781 aserciones y 127 rutas de identidad, 75 base y 52 complementarias. El ejecutor verifica contra ese SHA los blobs efectivos de registro y manifiesto antes de reutilizarla. No repite esos 72 perfiles.

La composición de Program.cs añade cuatro rutas posibles de producto (branding, intención, prueba y finalización); prueba y finalización son mutuamente excluyentes. La ruta privada del harness no es una ruta del producto. El universo es de 131 rutas posibles, no simultáneas (máximo 130).

## Ensayo
- 27 combinaciones de los tres interruptores de composición C05: ausente, false y true.
- 9 configuraciones inválidas de los interruptores y un perfil con los complementos de identidad activados.
- Oráculo independiente: 16 perfiles de registro exacto y 21 rechazos de arranque exactos. Se comparan método y patrón de ruta, se rechazan extras, omisiones, duplicados y rutas del harness.
- Se extraen las fuentes de HEAD a un directorio temporal, se verifica el blob revisado de Program.cs y se sustituye únicamente app.Run por una inspección de EndpointDataSource y disposición de la aplicación. Se compila .NET 10 con advertencias como errores. No se inicia listener ni se invocan endpoints; DSN sintética de loopback y claves efímeras. No se prueba conexión real a base de datos, autorización de solicitudes ni aislamiento operativo mediante este ensayo.
- El árbol original permanece intacto. El workflow compara los bytes crudos versionados y el diff antes y después, valida el alcance de tres adiciones y utiliza acciones fijadas por SHA con permisos de solo lectura.

## Evidencia previa al PR
Python: compilación sintáctica y self-test ejecutados localmente; 37 perfiles del oráculo, 8 resultados hostiles y 3 transformaciones inseguras rechazados. SHA-256 del ejecutor: 5bed620e1f742268ec3cab724bfc6c9c26c7989898a69effe217ae14d7155d06.
Validación local del YAML y sintaxis bash realizada. .NET no está instalado en el entorno local: los 37 perfiles reales requieren ejecución del workflow y verificación del marcador final. No se certifican por el self-test.

## Criterio de integración
PREMERGE y POSTMERGE satisfactorios, diferencia exacta del candidato integrado, marcador de la ejecución real y revisión de incidencias. I03 complementa SEC-01, no sustituye las evidencias de seguridad, rendimiento, revisión visual, ni las obligaciones de la matriz integral. No asigna nota de comprador ni certifica C07-04. Rollback: revertir el lote documental y de QA sin efectos sobre producto ni datos.
