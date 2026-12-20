# Plan de mejoras de TravelCompanion

| Base de trabajo | Valor verificado |
|---|---|
| Auditoría de origen | [AUDITORIA.md](AUDITORIA.md), única candidata en la raíz, sin sufijo. SHA-256 `A49A7BA0526DBF4D0FA31ED13EB4370E5CF445E85F1881A4E5BF4376F2505FD8`. |
| Commit auditado | `ae7f96e71d93812bd15879f568bc8aa825e14914` más el árbol local descrito abajo. |
| HEAD al preparar el plan | `ae7f96e71d93812bd15879f568bc8aa825e14914` en `main`. |
| Cambios locales relevantes | Documento de Figma preparado y modificado, mapa gratuito, recursos, proyectos y pruebas de MAUI modificados, pines y material de diseño sin seguimiento. La auditoría tampoco está en el índice. |
| Vigencia | Los 1.035 archivos de trabajo originales mantienen la huella `455F032F67B226BFFAFE185C12C9F08796A11032F7BFA2910712B31B4A232214`. La revisión de referencias, implementaciones y consumidores mantiene los 42 IDs. No se encontró una corrección sobrevenida. |
| Límites | Contraste estático y documental en Windows. Las ejecuciones previas pertenecen al Goal 1. Faltan pruebas nativas, Apple, integraciones externas, clientes históricos y varias carreras. El Goal 2 solo crea este plan. Sin producción, datos reales, cambios de código o configuración, commits ni PR. |

**Primera decisión urgente.** Encargar al responsable de infraestructura SEC-01 y al responsable de importaciones SEC-02. Hay planes seguidos con estado y una credencial incorporada a identificadores históricos. La vigencia y el alcance externo se desconocen. L-01 a L-03 reducen la exposición futura. No rotan credenciales ni corrigen datos previos ni limpian el historial. No esperar al fin de los lotes para decidir la contención operativa.

**Primera corrección de integridad.** Tras la prevención de filtraciones y la cobertura relacional, L-05 corrige dos éxitos aparentes de escritura en la cuenta. L-06 evita guardar en otro viaje del titular. L-07 limita la ventana de salida sin revocación. En compras, mantener fuera de alcance la activación de ventas hasta verificar recepción, reproceso, recuperación y devolución completos.

### Cambios previos que se deben preservar

- `docs/plans/figma-premium-pilot.md` tiene un alta de 28 líneas en el índice y edición posterior. El diff sin preparar suma 10 archivos, 131 inserciones y 12 eliminaciones. Los otros nueve son `M/Localization/AppResources.es.resx`, `M/Localization/AppResources.resx`, `M/Pages/FreeMapPage.xaml` y su archivo `.xaml.cs`, `M/Services/MapPinSelectionStyling.cs`, `M/TravelCompanion.Mobile.csproj`, `M/ViewModels/FreeMapViewModel.cs`, `TM/FreeMapViewModelTests.cs` y `TM/TravelCompanion.Mobile.Tests.csproj`.
- Antes de la auditoría había nueve archivos sin seguimiento. Se incluyen `docs/plans/free-map-pins.md`, una guía PDF en `outputs/`, `FreeMapPinIcons.cs` en `M/Platforms/Android` y `M/Platforms/Apple`, `M/Services/FreeMapPinStyle.cs` y cuatro SVG `pin_free`, `pin_pass` y sus variantes `_selected` en `M/Resources/Images`. Preservarlos, en particular al trabajar en L-13. No restaurar archivos enteros ni incorporar cambios ajenos.
- La huella usa las rutas de `git ls-files --cached --others --exclude-standard` ordenadas por `Sort-Object -Unique`, salvo ambos informes. Es el SHA-256 de los SHA-256 hexadecimales en mayúsculas de los contenidos unidos por LF sin salto final. Revisar además rutas, índice y diff. Una base distinta obliga a revalidar las fichas afectadas.

## Ejecución por defecto del Goal 3

**19 lotes LISTO, 13 DECIDIR, 14 VALIDAR, 5 DIFERIDO y 0 DESCARTADO.** Hay 25 defectos identificados, 6 hipótesis y 11 mejoras opcionales de la auditoría. Se separan otras 9 acciones con ID propio. Son 51 unidades de planificación, no 51 defectos. Ningún ID original queda sustituido. El estado expresa preparación para ejecutar. Toda implementación y verificación del cambio sigue pendiente.

**Orden exacto de ejecución**

[L-01](#l-01) → [L-02](#l-02) → [L-03](#l-03) → [L-04](#l-04) → [L-05](#l-05) → [L-06](#l-06) → [L-07](#l-07) → [L-08](#l-08) → [L-09](#l-09) → [L-10](#l-10) → [L-11](#l-11) → [L-12](#l-12) → [L-13](#l-13) → [L-14](#l-14) → [L-15](#l-15) → [L-16](#l-16) → [L-17](#l-17) → [L-18](#l-18) → [L-19](#l-19)

1. Ejecutar solo la secuencia indicada cuando se encargue la implementación. Empezar cada lote por el caso que falla o por la caracterización del comportamiento que hay que preservar. Hacer el cambio mínimo, ejecutar sus pruebas y comparar el diff. Una ficha corresponde a una unidad revisable de manera independiente. Las referencias a PR indican procedencia y no ordenan publicar cambios.
2. La prioridad representa urgencia. LISTO exige evidencia, reversión acotada, compatibilidad y aceptación comprobable. VALIDAR exige primero la prueba discriminante indicada. DECIDIR reserva autoridad sobre producto, datos, operación, permisos o contrato. DIFERIDO identifica el disparador para retomarlo. Usar DESCARTADO solo con evidencia de resolución, de ausencia del caso o de falta de beneficio. Una hipótesis sin reproducción concluyente sigue abierta.
3. Las dependencias son de ejecución. Las medidas fuera del repositorio corresponden exclusivamente a sus responsables. La decisión puede discutirse antes. Si una verificación necesaria falla, bloquear el lote afectado y sus dependientes y seguir con los independientes en el mismo orden. Documentar aparte toda verificación nativa impedida. Nunca promover un lote pendiente automáticamente por haber terminado su dependencia.
4. Si aparece la necesidad de modificar un contrato público, migrar datos, cambiar una política de acceso o rediseñar un subsistema, separar ese alcance en DECIDIR. Registrar opción autorizada, alcance, evidencia y fecha antes de reclasificar y volver a comprobar el orden. No hay autorizaciones de ese tipo en esta edición. No eliminar lectores anteriores, datos en cola, modos de acceso ni rutas por ausencia de llamadas directas.
5. Conservar validación de UX y validación de servidor, propiedad y viaje resueltos en backend, IA y secretos solo en servidor, control de versión, cancelación y degradación explícita. No introducir repositorios genéricos, mediador global, proyecto de persistencia ni cambio general de MVVM. La proyección, el cálculo de horarios y la coordinación HTTP tienen consumidores concretos. Los permisos, el redondeo y la vida de las cachés conservan sus reglas locales.

**Por qué cambia el orden de los PR sugeridos.** Se adelantan prevención, CI y persistencia porque reducen exposición o permiten verificar correcciones posteriores. El validador del servidor precede al acuse móvil para aislar las causas de un 304 erróneo. Se separan la contención de la migración, la selección de viaje del contrato de error y el tratamiento del recibo de su acuse. Las optimizaciones sin medición quedan fuera de la ruta ejecutable.

### Cómo usar las fichas

`A/`, `M/`, `S/` y `W/` corresponden a `src/TravelCompanion.Api/`, `src/TravelCompanion.Mobile/`, `src/TravelCompanion.Shared/` y `src/TravelCompanion.Notifications.Worker/`. `TA/`, `TM/` y `TS/` corresponden a `tests/TravelCompanion.Api.Tests/`, `tests/TravelCompanion.Mobile.Tests/` y `tests/TravelCompanion.Shared.Tests/`. Las referencias sin otro prefijo continúan en el mismo módulo. Las líneas corresponden a la instantánea indicada. Localizar por símbolo si cambian.

El backend usa ASP.NET Core MVC y Razor Pages, EF Core con Npgsql y PostgreSQL. API y MAUI referencian Shared. El worker referencia API. Mantener los ámbitos de EF por operación. La solución no incluye Mobile.Tests ni todos los bancos de rendimiento. Usar los proyectos explícitos de la guía de pruebas. Los cambios se limitan a los símbolos citados, sus pruebas y el soporte mínimo de prueba. Todo lo demás queda fuera de cada lote.

### Acciones que no tenían ID independiente

| ID asignado | Origen en AUDITORIA.md | Delimitación |
|---|---|---|
| PRE-01 | Plan de PR pequeños, línea 394 | Barrera preventiva del PR 1b, separada de la respuesta operativa SEC-01. |
| PRE-02 | Plan de PR pequeños, línea 394 | Contención del PR 1c, separada de la identidad y migración SEC-02. |
| EXT-01 | Asistente, planificación y compatibilidad, línea 374 | Contrato de conflictos, separado de la selección de viaje ITI-01. |
| EXT-02 | Riesgo de mantenimiento, línea 335 | Duplicación de ámbito local en Riesgo de mantenimiento. |
| EXT-03 | Riesgo de mantenimiento, línea 336 | Proyecciones de paquetes en Riesgo de mantenimiento. |
| EXT-04 | Gastos y diario, línea 364 | CSV temporal, en Gastos y diario. |
| EXT-05 | Arquitectura y operación, línea 380 | Límites de paginación en Arquitectura y operación. |
| EXT-06 | Arquitectura y operación, línea 381 | Cancelación del modelo en Arquitectura y operación. |
| EXT-07 | Asistente, planificación y compatibilidad, línea 372 | Reproducción de cola heredada en Asistente, planificación y compatibilidad. |

## Trazabilidad y aceptación por ID

La prioridad de los IDs originales proviene de la auditoría. La de PRE y EXT es una estimación de planificación. La columna de dependencias contiene lotes previos directos. El criterio se completa con las comprobaciones de la ficha enlazada.

| ID original o asignado | Prioridad | Estado del ID | Lote | Dependencias | Criterio de aceptación observable |
|---|---|---|---|---|---|
| SEC-01 | P0 | DECIDIR | [L-20](#l-20) | — | Responsable acredita rotación aplicable, restricciones de acceso y clon limpio sin estados o planes seguidos. |
| SEC-02 | P0 | DECIDIR | [L-21](#l-21) | L-02 | Dos importaciones y una renovación conservan un viaje y sus vínculos sin recuperar el PIN de identificadores, vista ni respuesta. |
| SEC-03 | P1 | LISTO | [L-03](#l-03) | L-02 | Los marcadores ficticios no aparecen en mensajes, propiedades, ámbitos ni excepciones y se conserva la correlación. |
| CTA-01 | P0 | LISTO | [L-05](#l-05) | L-04 | Correo nuevo recuperable y consentimiento en ambos sentidos coinciden con la relectura independiente. |
| CTA-02 | P1 | DECIDIR | [L-28](#l-28) | L-05 | Una negativa sin acuse sobrevive a reinicio y GET tardío. No se envían eventos anteriores al reactivar. |
| CTA-03 | P1 | LISTO | [L-07](#l-07) | — | El bloqueo local es inmediato y una lectura demorada válida origina un único intento de revocación del token anterior. |
| DAT-01 | P1 | DECIDIR | [L-27](#l-27) | — | Las escrituras posteriores no modifican un original ilegible, la cancelación se propaga y datos antiguos válidos siguen legibles. |
| DAT-02 | P2 | DECIDIR | [L-35](#l-35) | L-27 | ES y EN muestran el mismo vínculo y quitarlo se conserva tras reinicio y cambio de viaje. |
| ACC-01 | P1 | DECIDIR | [L-29](#l-29) | L-04 | Cada operación autorizada alcanza el servicio para el viaje propio. Las demás conservan la denegación sin bucles. |
| ACC-02 | P1 | DECIDIR | [L-30](#l-30) | L-07, L-22, L-27 | Un 401 actual no mantiene una sesión válida. Un 403 confirmado impide reutilizar el pase suspendido aun sin red. |
| ITI-01 | P1 | LISTO | [L-06](#l-06) | L-04 | Ambas rutas y los DTO antiguos solo escriben o repiten en el viaje activo del titular. |
| ITI-02 | P1 | DECIDIR | [L-31](#l-31) | L-27 | Tras perder la respuesta y reiniciar hay una reserva, un incremento y ningún diálogo de solapamiento falso. |
| COM-01 | P1 | DECIDIR | [L-32](#l-32) | L-04 | Tras caída, cada anulación autenticada deja revocación completa o marcador idempotente, sin esperar reentrega. |
| COM-02 | P1 | DIFERIDO | [L-33](#l-33) | L-32 | Un lote de 26 progresa en dos ciclos. Éxitos no reaparecen y cada fallo cuenta una vez. |
| COM-03 | P1 | DECIDIR | [L-34](#l-34) | — | Pantalla y recuperación de arranque eligen la misma evidencia del titular o dejan el intento pendiente. |
| AVI-01 | P1 | LISTO | [L-09](#l-09) | — | Un título válido al límite no impide encolar el lote ni despachar avisos previos. |
| ADM-01 | P1 | LISTO | [L-08](#l-08) | — | Seis dígitos válidos pasan en alta, editar en blanco conserva el hash y el login heredado sigue funcionando. |
| SYN-01 | P2 | LISTO | [L-12](#l-12) | L-11 | Tras 200, fallo de aplicación y reinicio, un 304 vuelve a intentar la agenda pendiente y cesa tras el acuse. |
| SYN-02 | P2 | LISTO | [L-11](#l-11) | — | Solo una representación equivalente recibe 304. Una etiqueta anterior desactualizada recibe 200. |
| SYN-03 | P1 | LISTO | [L-10](#l-10) | — | No se informa preparación completa sin catálogo verificado. Una respuesta vacía legítima sí puede completarla. |
| MAP-01 | P2 | LISTO | [L-13](#l-13) | — | Dos respuestas vacías y luego una ciudad permiten reintentar y recuperar la vista, incluso al reiniciar. |
| UI-01 | P2 | LISTO | [L-15](#l-15) | — | Tras reemplazo o salida, las tarjetas antiguas pueden recolectarse y cada tarjeta activa se actualiza una vez por cambio de idioma. |
| NET-01 | P2 | LISTO | [L-14](#l-14) | — | Dos consumidores comparten una llamada. Cancelar uno no corta al otro. Al salir el último no quedan claves huérfanas. |
| TOOL-01 | P2 | LISTO | [L-16](#l-16) | — | Compila desde fuentes limpias y completa los escenarios sintéticos con PostgreSQL aislado. |
| CI-01 | P1 | LISTO | [L-04](#l-04) | — | El filtro de CI descubre y ejecuta el caso con resultado Passed y conserva todos los demás. |
| H-01 | P1 | VALIDAR | [L-22](#l-22) | L-07 | Una respuesta demorada de A no puede guardar sesión, transferir datos, limpiar B ni navegar tras salir. |
| H-02 | P1 | VALIDAR | [L-23](#l-23) | L-06 | Dos efectos legítimos avanzan dos revisiones o una operación devuelve conflicto sin efecto parcial. |
| H-03 | P1 | VALIDAR | [L-24](#l-24) | — | Sin red, contenido vencido deja de ser visible y se preservan concesiones válidas y reservas propias. |
| H-04 | P2 | VALIDAR | [L-25](#l-25) | L-18 | Se documenta si el dato es alcanzable y la paridad de listado, búsqueda, detalle, alta y feedback. |
| H-05 | P1 | VALIDAR | [L-26](#l-26) | L-07 | Al cambiar el contexto no hay excepción, agenda anterior ni recordatorios cruzados. |
| H-06 | P2 | DECIDIR | [L-36](#l-36) | — | La baja respeta la regla aprobada sin permitir acceso ni republicación de una versión retirada. |
| M-01 | P2 | LISTO | [L-18](#l-18) | L-06 | Los tres consumidores producen la misma representación y decisiones. La consulta duplicada de destino se resuelve en un único método. |
| M-02 | P2 | LISTO | [L-19](#l-19) | — | Ranking y planificación conservan puntuación, selección y respuesta ante horarios inválidos o ausentes. |
| M-03 | P2 | DECIDIR | [L-37](#l-37) | — | Cada flujo interpreta los casos sin clave según la regla acordada y preserva toda clave explícita. |
| M-04 | P3 | DIFERIDO | [L-48](#l-48) | — | Coinciden resultados, selección, umbrales y desempates según la precisión de cada consumidor. |
| M-05 | P2 | LISTO | [L-17](#l-17) | L-08 | En intento exitoso equivalente se observa un SELECT menos con la misma política de colisiones. |
| M-06 | P3 | DIFERIDO | [L-49](#l-49) | — | Se conservan secciones y telemetría y disminuyen asignaciones sin romper consumidores. |
| M-07 | P2 | VALIDAR | [L-39](#l-39) | L-09 | Disminuyen comandos por ciclo sin cambiar el conjunto elegible ni duplicar efectos en el ensayo. |
| M-08 | P2 | VALIDAR | [L-40](#l-40) | — | Bajan lecturas, asignaciones o p95 con idéntico orden, visibilidad e invalidación inmediata. |
| M-09 | P2 | VALIDAR | [L-41](#l-41) | — | Mejoran duración del bloqueo y p95 del escritor concurrente sin conversión parcial ni revisión perdida. |
| M-10 | P2 | VALIDAR | [L-42](#l-42) | — | Para fotos nuevas mejoran bytes y memoria o p95 sin degradar orientación, privacidad ni lectura previa. |
| M-11 | P2 | VALIDAR | [L-43](#l-43) | L-27 | Por carga se leen enlaces una vez y se valida cada documento único con los mismos indicadores de disponibilidad. |
| EXT-02 | P3 | DIFERIDO | [L-50](#l-50) | — | La misma entrada produce las mismas claves y rechaza los mismos contextos obsoletos. |
| EXT-03 | P3 | DIFERIDO | [L-51](#l-51) | — | El mismo paquete y usuario producen el mismo DTO y acceso con igual o menor SQL. |
| EXT-04 | P2 | VALIDAR | [L-44](#l-44) | — | La segunda cuenta no lee ni sobrescribe la exportación de la primera y se respeta la entrega elegida. |
| EXT-07 | P1 | VALIDAR | [L-47](#l-47) | L-07 | Ningún elemento se envía con credenciales de otro contexto ni se pierde un pendiente ajeno. |
| EXT-01 | P1 | DECIDIR | [L-38](#l-38) | L-06 | El cliente reconoce cambio de viaje y revisión en ES y EN y sigue funcionando con servidores anteriores. |
| EXT-05 | P2 | VALIDAR | [L-45](#l-45) | — | Una página válida fuera del conjunto no devuelve filas iniciales ni 500 y mantiene metadatos coherentes. |
| EXT-06 | P2 | VALIDAR | [L-46](#l-46) | L-03 | Tras cancelación real no se genera trabajo posterior y una caída del modelo conserva la respuesta determinista. |
| PRE-01 | P0 | LISTO | [L-01](#l-01) | — | Un plan ficticio con sufijo queda ignorado y las variables privadas quedan fuera del contexto Docker. |
| PRE-02 | P0 | LISTO | [L-02](#l-02) | — | El resumen visible y el evento estructurado omiten el identificador derivado del PIN. La carga oculta se trata en SEC-02. |

## Estado de los lotes

El riesgo estima el daño de una regresión. El esfuerzo orientativo es S para cambio local, M para varias piezas o integración y L para coordinación, datos o incertidumbre alta. La columna PR remite a AUDITORIA.md, líneas 389–406. El guion indica independencia. Las letras de prueba se explican en la [guía de pruebas](#guía-de-pruebas-del-goal-3).

| Lote | Estado del lote | ID | PR de origen | Dependencias | Riesgo | Esfuerzo | Pruebas |
|---|---|---|---|---|---|---|---|
| [L-01](#l-01) | LISTO | PRE-01 | 1b | — | Bajo | S | G |
| [L-02](#l-02) | LISTO | PRE-02 | 1c | — | Bajo | S | A |
| [L-03](#l-03) | LISTO | SEC-03 | 1c | L-02 | Bajo | S | A W |
| [L-04](#l-04) | LISTO | CI-01 | 1a | — | Bajo | S | A P C |
| [L-05](#l-05) | LISTO | CTA-01 | 2a | L-04 | Medio | S | A P |
| [L-06](#l-06) | LISTO | ITI-01 | 6a | L-04 | Medio | M | A P S |
| [L-07](#l-07) | LISTO | CTA-03 | 3a | — | Medio | M | M A N |
| [L-08](#l-08) | LISTO | ADM-01 | 8a | — | Bajo | S | A |
| [L-09](#l-09) | LISTO | AVI-01 | 9a | — | Medio | S | A W P S |
| [L-10](#l-10) | LISTO | SYN-03 | 10c | — | Bajo | S | M A N |
| [L-11](#l-11) | LISTO | SYN-02 | 10b | — | Bajo | S | A M |
| [L-12](#l-12) | LISTO | SYN-01 | 10a | L-11 | Medio | M | M A N |
| [L-13](#l-13) | LISTO | MAP-01 | 10c | — | Bajo | S | M N |
| [L-14](#l-14) | LISTO | NET-01 | 9b | — | Medio | M | A |
| [L-15](#l-15) | LISTO | UI-01 | 11a | — | Medio | S | M N |
| [L-16](#l-16) | LISTO | TOOL-01 | 11b | — | Bajo | S | T P |
| [L-17](#l-17) | LISTO | M-05 | 8a | L-08 | Bajo | S | A P |
| [L-18](#l-18) | LISTO | M-01 | 12 | L-06 | Bajo | S | A P |
| [L-19](#l-19) | LISTO | M-02 | 12 | — | Bajo | S | A |
| [L-20](#l-20) | DECIDIR | SEC-01 | 0 y 1b | — | Crítico | L | G |
| [L-21](#l-21) | DECIDIR | SEC-02 | 0 y 8b | L-02 | Alto | L | A P G |
| [L-22](#l-22) | VALIDAR | H-01 | 3a | L-07 | Alto | M | M A N |
| [L-23](#l-23) | VALIDAR | H-02 | 6b | L-06 | Alto | M | A P |
| [L-24](#l-24) | VALIDAR | H-03 | 5b | — | Alto | M | S M N |
| [L-25](#l-25) | VALIDAR | H-04 | 12 | L-18 | Medio | S | A S P |
| [L-26](#l-26) | VALIDAR | H-05 | 3b | L-07 | Alto | M | M N |
| [L-27](#l-27) | DECIDIR | DAT-01 | 4a | — | Alto | M | M N |
| [L-28](#l-28) | DECIDIR | CTA-02 | 2b | L-05 | Alto | M | M A N |
| [L-29](#l-29) | DECIDIR | ACC-01 | 5a | L-04 | Alto | M | A P M N |
| [L-30](#l-30) | DECIDIR | ACC-02 | 5b | L-07, L-22, L-27 | Alto | M | M A N |
| [L-31](#l-31) | DECIDIR | ITI-02 | 6c | L-27 | Alto | M | M A P N |
| [L-32](#l-32) | DECIDIR | COM-01 | 7a | L-04 | Alto | M | A P |
| [L-33](#l-33) | DIFERIDO | COM-02 | 7b | L-32 | Alto | M | A P |
| [L-34](#l-34) | DECIDIR | COM-03 | 7c | — | Alto | M | M A N |
| [L-35](#l-35) | DECIDIR | DAT-02 | 4b | L-27 | Alto | M | M N |
| [L-36](#l-36) | DECIDIR | H-06 | 12 | — | Alto | M | A P |
| [L-37](#l-37) | DECIDIR | M-03 | 12 | — | Medio | M | S M A N |
| [L-38](#l-38) | DECIDIR | EXT-01 | 6a | L-06 | Medio | S | A S M |
| [L-39](#l-39) | VALIDAR | M-07 | 13 | L-09 | Medio | M | W P |
| [L-40](#l-40) | VALIDAR | M-08 | 13 | — | Medio | M | A M N |
| [L-41](#l-41) | VALIDAR | M-09 | 13 | — | Alto | M | A P |
| [L-42](#l-42) | VALIDAR | M-10 | 13 | — | Medio | M | M N |
| [L-43](#l-43) | VALIDAR | M-11 | 13 | L-27 | Medio | S | M N |
| [L-44](#l-44) | VALIDAR | EXT-04 | adicional | — | Medio | S | M N |
| [L-45](#l-45) | VALIDAR | EXT-05 | adicional | — | Medio | S | A P |
| [L-46](#l-46) | VALIDAR | EXT-06 | adicional | L-03 | Medio | S | A |
| [L-47](#l-47) | VALIDAR | EXT-07 | 3a complementario | L-07 | Alto | M | M A N |
| [L-48](#l-48) | DIFERIDO | M-04 | 12 | — | Medio | S | S M A |
| [L-49](#l-49) | DIFERIDO | M-06 | 12 | — | Medio | S | M N |
| [L-50](#l-50) | DIFERIDO | EXT-02 | 12 complementario | — | Bajo | S | M |
| [L-51](#l-51) | DIFERIDO | EXT-03 | 12 complementario | — | Medio | S | A P |

## Decisiones pendientes

Cada recomendación es una propuesta para el responsable indicado. No ejecutar ninguna opción por silencio ni por prioridad. En L-20 y L-21 la contención operativa es urgente e independiente de las dependencias de desarrollo.

| Lote e ID | Quién decide | Opciones, recomendación y efecto de aplazar |
|---|---|---|
| [L-20](#l-20) · SEC-01 | Infraestructura y seguridad | Opción A, revocar o rotar, restringir y quitar del índice sin reescritura. Opción B, añadir saneamiento coordinado de historial y copias. Recomiendo A de inmediato por el responsable y B según alcance. Postergar deja accesibles copias posiblemente vigentes. |
| [L-21](#l-21) · SEC-02 | Importación y seguridad | A, exigir ID estable del sistema de origen. B, asignar uno opaco en servidor con asociación explícita para reimportar. Recomiendo A si existe garantía de estabilidad y B en otro caso. Para la vista, ticket privado temporal frente a volver a adjuntar el archivo. Recomiendo ticket acotado al administrador. Postergar mantiene históricos sensibles y riesgo de duplicación al rotar. |
| [L-27](#l-27) · DAT-01 | Producto y datos móviles | A, bloquear escritura en el ámbito afectado y permitir relectura segura. B, conservar aparte el original y abrir un espacio nuevo con recuperación guiada. Recomiendo A para datos personales, recarga solo de cachés regenerables. Postergar expone borradores y pendientes a sobrescritura. |
| [L-28](#l-28) · CTA-02 | Producto y privacidad | A, hacer prevalecer la retirada local hasta confirmación y nueva decisión explícita. B, conciliar mediante versión del servidor compartida entre dispositivos, con cambio de contrato. Recomiendo A en esta etapa. Postergar permite que un GET reactive la captura. |
| [L-29](#l-29) · ACC-01 | Producto y API | A, sincronizar lo básico para el viaje vigente autorizado. B, mantenerlo local en Free con aviso. Recomiendo A si producto confirma la promesa de sincronización, manteniendo desglose y exportación restringidos. Postergar mantiene operaciones en cola sin salida. |
| [L-30](#l-30) · ACC-02 | Seguridad y producto | A, invalidar el pase concreto ante negativa inequívoca hasta verificación en línea. B, bloquear temporalmente toda función premium del viaje ante cualquier ambigüedad. Recomiendo A y tratar por separado cada recurso. Postergar permite recuperar una autorización antigua. Ninguna opción habilita acceso revocado conocido. |
| [L-31](#l-31) · ITI-02 | Producto y móvil | A, guardar intención mínima cifrada antes del envío y conciliar por la clave al reabrir. B, conservar clave solo en memoria y exigir conciliación explícita de agenda tras reiniciar. Recomiendo A después de DAT-01, con caducidad y eliminación acordadas. B exige que el usuario resuelva la ambigüedad. Postergar deja reintentos confusos. |
| [L-32](#l-32) · COM-01 | Operaciones de tienda y API | A, aplicar la misma semántica a todos los recibos pendientes verificados tras conciliación previa. B, tratar en una operación aparte la cola anterior y limitar inicialmente el cambio a nuevos recibos. Recomiendo B si no hay inventario conciliado. Postergar deja devoluciones posiblemente pendientes. No habilitar ventas como parte de este trabajo. |
| [L-34](#l-34) · COM-03 | Compras y móvil | A, conservar pendiente toda evidencia sin cuenta demostrable. B, aceptar solo el caso legado único sin contradicción para verificación por servidor. Recomiendo B si se confirma compatibilidad con la prueba actual, nunca ante contradicción explícita. Postergar deja compras difíciles de recuperar. |
| [L-35](#l-35) · DAT-02 | Producto y datos móviles | A, resolver conflictos por reserva con confirmación. B, elegir una copia completa autoritativa por idioma y conservar la otra para revisión. Recomiendo A por ausencia de marcas. Postergar mantiene vínculos invisibles al cambiar idioma. |
| [L-36](#l-36) · H-06 | Responsable de datos | A, retener solo el marcador de versión y anonimizar contenido. B, conservar historial privado con plazo y acceso definidos. Recomiendo A salvo necesidad documentada de B. Postergar mantiene información más allá de la baja sin criterio definido. |
| [L-37](#l-37) · M-03 | Producto y calendario | A, usar cortes de agenda solo para inferencia. B, mantener cortes distintos por flujo documentando la diferencia. Recomiendo A y preservar bloques explícitos de producto. Postergar mantiene inconsistencias de presentación. |
| [L-38](#l-38) · EXT-01 | Responsables de API y móvil | A, añadir un código opcional versionado. B, mantener mensajes e inferencia local. Recomiendo A con pruebas cruzadas. Postergar deja la invalidación ligada a una traducción. |

## Fichas ejecutables por defecto

<a id="l-01"></a>

### L-01 · Prevenir nuevas copias accidentales

**PRE-01 · LISTO · P0 · riesgo bajo · S · pruebas G**
Independiente. Origen en `AUDITORIA.md:394`.

- **Código y consumidores** — `infra/terraform/.gitignore:1-8`, `.dockerignore:5-14`, `Dockerfile:11`, regla de inclusión de COPY.
- **Motivo del estado** — El patrón existente omite los sufijos observados. Docker excluye planes, pero no terraform.tfvars. Es una corrección local independiente del tratamiento de los cuatro binarios.
- **Pasos y límites** — Añadir tfplan* en la carpeta de infraestructura y excluir los tfvars privados del contexto con patrones específicos de infra/terraform para *.tfvars y *.tfvars.json sin ocultar ejemplos de configuración. No tocar el índice, archivos de planes, variables reales, rotación, historial o despliegue. El control de planes ya seguidos queda en SEC-01.
- **Verificación** — Comparar git check-ignore -v --no-index infra/terraform/tfplan-ejemplo antes y después. Probar nombres de estado, variables y ejemplos en árbol ficticio sin secretos. Verificar reglas de Docker con una muestra local mínima, sin enviar el contexto real. Los cuatro nombres ya seguidos no deben cambiar.
- **Reversión** — Revertir solo los dos patrones añadidos, sin recuperar ni copiar archivos privados.

<a id="l-02"></a>

### L-02 · Suprimir el identificador de importación en log y resumen

**PRE-02 · LISTO · P0 · riesgo bajo · S · pruebas A**
Independiente. Origen en `AUDITORIA.md:394`.

- **Código y consumidores** — `A/Services/TripWorkbookImportService.cs:261-271` ImportAsync, `A/Pages/Admin/TripImport.cshtml:78-91` y su modelo OnPostImportAsync.
- **Motivo del estado** — El identificador derivado llega a ambos sitios aunque exista hash. Quitar su presentación no requiere redefinir la clave.
- **Pasos y límites** — Quitar la propiedad estructurada y su argumento. Conservar contadores y correlación no sensible. Separar el contenido visual que depende del condicional sin imprimir el identificador. No modificar la identidad, el XLSX reenviado, el correo o las relaciones.
- **Verificación** — Extender AdminWorkbookImportPageTests y capturar ILogger con datos ficticios. Comparar evento, propiedades y texto visible de vista previa y confirmación. Reimportar sin duplicar. La carga Base64 no se considera saneada aquí.
- **Reversión** — Revertir ajustes de presentación manteniendo el campo sensible suprimido. No restaurar valores en los logs.

<a id="l-03"></a>

### L-03 · Minimizar trazas en API y worker

**SEC-03 · LISTO · P1 · riesgo bajo · S · pruebas A W**
Requiere L-02. Origen en `AUDITORIA.md:61-68`.

- **Código y consumidores** — `A/Services/TravelChatService.cs:1471-1536` LogIntentClassification y resultado, `A/Services/UserInvitationSender.cs:10-18`, `A/Middleware/RequestObservabilityMiddleware.cs:27-45`, `W/Services/LoggingNotificationSender.cs:12-21` SendAsync.
- **Motivo del estado** — La muestra conserva palabras cortas. Invitación y emisor simulado incluyen correo o contenido de reserva. PRE-02 cubre el importador, sin repetirlo aquí.
- **Pasos y límites** — Eliminar muestras, títulos, identificadores personales, enlaces y correo de las propiedades y de la plantilla. Usar categoría, cantidad, estado y traza opaca. Para rutas variables usar plantilla o categoría cerrada. Mantener el aviso administrativo previsto, sin mostrar la contraseña en pruebas. No cambiar telemetría de negocio, proveedor ni política de consentimiento.
- **Verificación** — Forzar intención no reconocida, invitación, ruta variable, fallo y aviso elegible en el emisor falso. Comparar salida estructurada y texto con marcadores, incluido nombre breve sin dígitos. Verificar correlación y que la versión de producción no registre códigos de verificación. Revisar la simulación de código en `A/Services/TransactionalEmailSender.cs:21-30` sin activar el envío.
- **Reversión** — Restaurar el formato operativo anterior únicamente con campos eliminados o suprimidos. No volver a emitir datos.

<a id="l-04"></a>

### L-04 · Incluir la prueba relacional del catálogo separado

**CI-01 · LISTO · P1 · riesgo bajo · S · pruebas A P C**
Independiente. Origen en `AUDITORIA.md:282-289`.

- **Código y consumidores** — `TA/FreeBuilderTrialTests.Places.cs:15-36` Separate_places_database_changes_are_visible_without_sync_and_saved_travel_survives_withdrawal, `TA/PostgresItineraryIdempotencyTests.cs:314-323` PostgresFact, `azure-pipelines.yml:92` y 152-163.
- **Motivo del estado** — La primera ejecución puede omitirlo sin conexión de prueba. El filtro por nombre de la segunda no ve el nombre del atributo. Ejecutarlo en toda la suite local no prueba el filtro.
- **Pasos y límites** — Prefijar solo el nombre del método de prueba con Postgres_ siguiendo las demás pruebas. Mantener el atributo y el filtro actual. No rediseñar categorías, ampliar permisos de CI ni iniciar una canalización remota.
- **Verificación** — Comparar conjuntos de casos descubiertos normalizando el cambio de nombre. El nuevo nombre debe aparecer exactamente una vez en el TRX de C, ejecutado con clúster aislado que admita crear una base temporal adicional. Comprobar la retirada del lugar y la conservación del viaje.
- **Reversión** — Revertir el nombre del método y documentar que el hueco vuelve a quedar abierto.

<a id="l-05"></a>

### L-05 · Persistir cuenta y consentimiento con seguimiento

**CTA-01 · LISTO · P0 · riesgo medio · S · pruebas A P**
Requiere L-04. Origen en `AUDITORIA.md:72-86`.

- **Código y consumidores** — `A/Services/UserSessionService.cs:81-89` GetSessionContextAsync, `A/Services/EmailAccountService.cs:114-124` y 182-204 VerifyCodeAsync, 226-233 UpdateAnalyticsConsentAsync, `A/Controllers/AccountController.cs:24-45`, `M/ViewModels/AccountViewModel.cs:149-175`.
- **Motivo del estado** — Las dos sondas del informe confirmaron un éxito aparente sobre una copia separada. La cuenta ya existente se consulta con seguimiento.
- **Pasos y límites** — Antes de modificar, resolver por ID la entidad activa con seguimiento en el ámbito de escritura. Mantener la lectura de sesión sin seguimiento, OTP, transacción, fusión, revocación y el DTO actual. No adjuntar el grafo ni corregir históricos en lote. Separar dentro del lote las dos regresiones.
- **Verificación** — Ampliar CommercePlanningTests y probar HTTP con contextos separados y PostgreSQL. Alta de correo nuevo, existente y ajeno, cierre y recuperación. Perder el acuse después del commit y comprobar consumo único del desafío y recuperación con código nuevo. PUT seguido de GET para true y false, rechazo sin sesión e ingesta con permiso retirado.
- **Reversión** — Revertir únicamente las dos consultas de escritura. Conservar datos ya confirmados, sin deshacer negativas ni reactivar sesiones.

<a id="l-06"></a>

### L-06 · Restringir el alta del asistente al viaje resuelto

**ITI-01 · LISTO · P1 · riesgo medio · M · pruebas A P S**
Requiere L-04. Origen en `AUDITORIA.md:151-160`.

- **Código y consumidores** — `A/Controllers/AiController.cs:167-203` SaveItineraryItem, `A/Services/ItineraryService.cs:45-87` y 183-209 SaveItineraryItemAsync, `S/Dtos/TravelChatDtos.cs:152-169`, `M/ViewModels/TravelChatViewModel.cs:1255-1268`.
- **Motivo del estado** — El controlador ya autoriza la edición del contexto. La búsqueda posterior omite el viaje y permite coincidencias propias por fecha. Es cumplimiento de la restricción existente del viaje seleccionado, sin cambiar permisos por modalidad.
- **Pasos y límites** — En el controlador contrastar el ID esperado opcional con el de la sesión antes de cualquier repetición. Usar una copia interna de la petición con ExpectedTripId fijado por el servidor. Filtrar por ese viaje, titular, publicación, estado no archivado, destino y fecha antes de consultar la clave. Mantener controles de modo, capacidad y prueba. No cambiar IItineraryService ni el contrato HTTP, los alias o la deduplicación. Nunca elegir otro viaje si falta contexto autorizado.
- **Verificación** — Agregar a TravelChatEndpointTests y PostgresItineraryIdempotencyTests casos de dos viajes solapados, fecha solo del inactivo, archivado, ajeno, sin viaje, esperado distinto y cliente que omite el campo. Con ambas rutas, perder acuse y repetir la misma clave. Comparar reserva, señal y revisión por viaje. Mantener 401, denegación y conflicto según contrato vigente.
- **Reversión** — Retirar la refactorización de consulta manteniendo una guarda de igualdad en la entrada. No mover reservas previas ni reabrir selección ambigua.

<a id="l-07"></a>

### L-07 · Cerrar localmente y revocar la credencial saliente

**CTA-03 · LISTO · P1 · riesgo medio · M · pruebas M A N**
Independiente. Origen en `AUDITORIA.md:97-104`.

- **Código y consumidores** — `M/Services/SessionLogoutService.cs:22-50` LogoutAsync, `M/Services/AuthSessionService.cs:281-301` y 386-426 BeginLogout y Clear, `M/AppShell.xaml.cs:149-165`, `A/Controllers/AuthController.cs:243-248` y `A/Services/UserSessionService.cs:159-181`.
- **Motivo del estado** — El puntero se lee con la guarda normal, que invalida la lectura iniciada al salir. El límite de un segundo solo protege HTTP.
- **Pasos y límites** — Añadir una operación interna de salida que capture la referencia saliente bajo el bloqueo existente y marque la salida de inmediato. Leer con espera acotada para revocar antes de borrar, cerrar en finally y limitar limpieza al contexto saliente. Mantener GetTokenAsync, firma pública, compatibilidad del token anterior y limpieza local aun sin red. Sin almacenar token adicional ni reintentos permanentes. La lectura especial solo sirve para revocar la credencial capturada. No exponerla a llamadas ordinarias ni mantener el bloqueo durante E/S.
- **Verificación** — Extender AuthSessionAtomicTests y AuthSessionLogoutTests. Demorar SecureStorage y HTTP por separado, doble salida, fallo, reinicio y cuenta B. Con lectura dentro del plazo exigir un POST de A, 401 tras acuse y B intacta. Si falla lectura, salida local comprobable sin espera indefinida. Cubrir además la coordinación real, no solo el doble.
- **Reversión** — Revertir la operación interna manteniendo el marcado local inmediato y el borrado seguro. No recuperar credenciales borradas.

<a id="l-08"></a>

### L-08 · Alinear el PIN de nueva emisión en Razor

**ADM-01 · LISTO · P1 · riesgo bajo · S · pruebas A**
Independiente. Origen en `AUDITORIA.md:218-223`.

- **Código y consumidores** — `A/Pages/Admin/Reservations.cshtml.cs:114-130` OnPostSaveTripAsync, 884-885 TripForm.AccessPin y 903-915 ApplyTo, `A/Pages/Admin/Reservations.cshtml:56-59`, `A/Services/AccessPinAvailability.cs:10-23`.
- **Motivo del estado** — El manejador exige cuatro donde formulario, editor e importador exigen seis. Hay una regla de emisión inequívoca. Autenticación histórica tiene otra función.
- **Pasos y límites** — Alinear solo el chequeo del manejador con seis y la normalización actual. Mantener validación del modelo, reserva, disponibilidad y hash. No redefinir el conjunto de caracteres o las reglas de login y semillas ni migrar PIN anteriores.
- **Verificación** — Además de AdminReservationsPageTests directos, enviar formularios Razor con Admin y antifalsificación. Probar cuatro, seis, vacío al editar, espacios, no numérico, reservado, colisión con viaje o borrador y rol inválido. Comprobar acceso histórico de cuatro y seis por API.
- **Reversión** — Revertir el cambio de validación solo en Reservations. No alterar los hashes.

<a id="l-09"></a>

### L-09 · Acotar títulos y aislar el despacho de avisos

**AVI-01 · LISTO · P1 · riesgo medio · S · pruebas A W P S**
Independiente. Origen en `AUDITORIA.md:209-216`.

- **Código y consumidores** — `S/Dtos/ItineraryBuilderDtos.cs:39-60`, `S/ReservationReminderPolicy.cs:7-13`, `A/Data/TravelCompanionDbContext.cs:297` y 508-514, `W/Services/TravelNotificationScheduler.cs:41-90` y 259-264 CreateTitle, `W/NotificationWorker.cs:33-54` RunOnceAsync.
- **Motivo del estado** — El prefijo puede superar los 160 caracteres de destino. El ciclo comparte ámbito ante fallo. La política de elegibilidad ya existe.
- **Pasos y límites** — Limitar el título compuesto sin partir grafemas, conservar el original y ambos prefijos. Separar encolado y despacho en ámbitos limpios con fallos independientes. Respetar cancelación antes de despachar. No ampliar columnas ni activar push.
- **Verificación** — Con PostgreSQL y emisor simulado usar título de 160 caracteres, emoji y combinaciones al límite, uno normal y otro aviso vencido para envío. Verificar título íntegro en reserva, bandeja válida, despacho tras fallo de encolado y ausencia de nuevas filas al repetir. Comprobar cancelación explícita.
- **Reversión** — Restituir composición y ciclo por separado solo con protección de longitud equivalente. No borrar la bandeja ni reenviar avisos.

<a id="l-10"></a>

### L-10 · Distinguir catálogo pendiente de vacío válido

**SYN-03 · LISTO · P1 · riesgo bajo · S · pruebas M A N**
Independiente. Origen en `AUDITORIA.md:243-250`.

- **Código y consumidores** — `A/Controllers/MobileController.cs:270-280` y 313-320, `M/Services/MobileBootstrapStore.cs:144-152`, `M/Services/OfflineTripPreparationService.cs:38-46` y 72-77, `M/Services/TripPreparationProgress.cs:9-21`, TripPreparationViewModel y ScheduleViewModel.
- **Motivo del estado** — El servidor expresa indisponibilidad. El manifiesto declara places disponible por defecto. Un reemplazo del mismo destino puede rescatar datos sin garantizar actualidad.
- **Pasos y límites** — Al formar los recursos usar CatalogAvailable y el estado pendiente existente. Conservar visible como antigua solo la copia del contexto correcto. Si no se conoce su vigencia, dejar pendiente la actualización. Mantener el contrato del manifiesto sin inventar estados ni inferir disponibilidad por Count. Reutilizar textos ES/EN.
- **Verificación** — Extender OfflinePreparationTests pasando por el servicio real. Comparar manifiesto, estado de Carpeta y Hoy y evento final para instalación limpia, catálogo caído, otra ciudad, copia anterior, vacío válido y recuperación. Reiniciar y probar cancelación a mitad.
- **Reversión** — Revertir la decisión de estado y recalcular la preparación en el siguiente intento. No descartar copias locales.

<a id="l-11"></a>

### L-11 · Cubrir el estado representado con el ETag

**SYN-02 · LISTO · P2 · riesgo bajo · S · pruebas A M**
Independiente. Origen en `AUDITORIA.md:236-241`.

- **Código y consumidores** — `A/Controllers/MobileController.cs:95-118` GetSyncState, `A/Services/FreeTrialAccessService.cs:37-65`, `M/Services/MobileSyncStateStore.cs:161-177` y TravelCompanionApiClient.GetMobileSyncStateAsync.
- **Motivo del estado** — El validador manual no incluye todos los campos de TrialAccess, AccessMode y DestinationSlug. El cliente trata la etiqueta como opaca.
- **Pasos y límites** — Calcular una huella determinista de todos los campos del DTO que determinan la respuesta en la función local, con representación estable y contexto ya autorizado. Mantener semántica HTTP y DTO. No compartir caché entre usuarios ni añadir un almacén global.
- **Verificación** — Ampliar MobileSyncStateEndpointTests. Mutar un campo cada vez, incluidos cuota, política, precio, modo, slug y catálogo. Comparar cuerpo, ETag y estado con y sin If-None-Match y con etiqueta m2 previa. Medir asignaciones y tiempo de serialización en N peticiones iguales para controlar el coste.
- **Reversión** — Volver al generador previo con invalidación de la etiqueta, sin modificar datos del viajero.

<a id="l-12"></a>

### L-12 · Acusar agenda solo después de aplicarla

**SYN-01 · LISTO · P2 · riesgo medio · M · pruebas M A N**
Requiere L-11. Origen en `AUDITORIA.md:227-234`.

- **Código y consumidores** — `M/Services/MobileSyncCacheEntry.cs:5-30` Observe y Compare, `M/Services/MobileSyncStateStore.cs:69-87` y 161-185, `M/Services/OfflineSyncCoordinator.cs:79-152` SynchronizeVersionsAsync, `M/Services/MobileBootstrapStore.cs:246-256` y 288-300.
- **Motivo del estado** — La revisión observada avanza antes que la persistida. SaveCurrentAsync modifica memoria antes de escribir dos copias. Un cambio de contexto por ApplySyncState puede cortar el ciclo.
- **Pasos y límites** — Distinguir la versión aplicada de la observada con la revisión de la agenda persistida y reintentar mientras difieran. Conservar la pendiente hasta que las escrituras del mismo ámbito concluyan, sin alterar registros públicos o migrar archivos. No confiar solo en la memoria. Reutilizar el patrón de acuse de catálogo. En Free usar la ruta de bootstrap permitida, sin habilitar /api/me/schedule. Evitar doble carga inicial y descartar acuses de otras generaciones. Probar también el caso en que solo una de las copias avance de revisión. Si el diseño exige migración o cambio de formato, separar ese alcance en DECIDIR.
- **Verificación** — Controlar llamadas en secuencia 200, agenda nula, ReplaceScheduleAsync falso o segunda escritura fallida, reinicio y 304. Comprobar reintento sin esperar caducidad, una aplicación, cero descargas redundantes tras éxito. Probar cambio de cuenta, viaje, versión por trial y reconexión. Conservar el acuse local de edición.
- **Reversión** — Retirar la comparación añadida y forzar un refresco normal del ámbito en la próxima sesión. No eliminar agenda ni pendientes.

<a id="l-13"></a>

### L-13 · Recuperar el mapa sin ciudades

**MAP-01 · LISTO · P2 · riesgo bajo · S · pruebas M N**
Independiente. Origen en `AUDITORIA.md:252-257`.

- **Código y consumidores** — `M/ViewModels/FreeMapViewModel.cs:137-141`, 259-290 LoadInitialAsync y 300-339 LoadSelectedCityAsync, `M/Services/FreeMapStore.cs:35-56` y 93-113, `M/Pages/FreeMapPage.xaml:202-206`.
- **Motivo del estado** — Una lista vacía se almacena como éxito y la siguiente carga retorna sin revalidar. Los filtros de excepción en las líneas 286 y 336 exigen un valor que ya habría hecho retornar.
- **Pasos y límites** — Usar la copia como resultado satisfactorio solo con ciudades utilizables. Revisar allowCacheFallback y retirar únicamente las ramas imposibles. Mantener acción de reintento y error localizados. No alterar los pines, selección, imágenes ni estilos que ya estaban en el árbol.
- **Verificación** — Extender FreeMapViewModelTests. Simular vacío, vacío y ciudad, misma instancia y reapertura con caché. Contar solicitudes y verificar botón, cancelación, cambio de sesión y ciudad válida sin marcadores. Correr los casos previos de selección ES/EN.
- **Reversión** — Revertir únicamente los cambios nuevos en ramas y pruebas sin restaurar archivos completos del mapa.

<a id="l-14"></a>

### L-14 · Separar cancelación individual y vida de la petición compartida

**NET-01 · LISTO · P2 · riesgo medio · M · pruebas A**
Independiente. Origen en `AUDITORIA.md:268-273`.

- **Código y consumidores** — `A/Services/GoogleRoutesService.cs:28-60` EstimateAsync, `A/Services/GooglePlacesService.cs:33-45`, 76-88, 141-162 y 222-240 AwaitSharedAsync, `A/Program.cs:166-169`.
- **Motivo del estado** — Routes elimina solo al terminar la espera de un cliente. Places incorpora el token del primero. `TA/GooglePlacesServiceTests.cs:166-201` obliga a compartir y a propagar al transporte la cancelación del único consumidor.
- **Pasos y límites** — Retirar por clave e instancia al completar, incluso si ya no hay interesados. Separar esperas y límite propio. En Places contar interesados de forma segura para cancelar el transporte cuando se retira el último, incluidas carreras con otra llamada. Mantener semáforo, límites y espera tras errores. Usar un auxiliar interno pequeño solo si ambos requieren el mismo protocolo de retirada. Si sus reglas de cancelación difieren, mantenerlas locales. Sin biblioteca de resiliencia nueva.
- **Verificación** — Extender GoogleRoutesServiceTests y GooglePlacesServiceTests con transporte bloqueado. Probar cancelar primero, último, todos, timeout, error y reemplazo de la misma clave. Comparar llamadas, cancelaciones, claves residuales y memoria tras N y 2N claves. No usar ubicaciones reales.
- **Reversión** — Volver por proveedor al manejo previo y conservar los límites de tiempo. No mantener dos consumidores con tokens acoplados como solución final.

<a id="l-15"></a>

### L-15 · Liberar tarjetas del asistente

**UI-01 · LISTO · P2 · riesgo medio · S · pruebas M N**
Independiente. Origen en `AUDITORIA.md:259-266`.

- **Código y consumidores** — `M/Services/LocalizationResourceManager.cs:10-24`, `M/ViewModels/TravelChatCardViewModel.cs:19-36` y 244-266, `M/ViewModels/TravelChatViewModel.cs:415-456` y 1600-1638 OnCultureChanged, parciales DayPlanning y FreeTime.Options.
- **Motivo del estado** — El evento global retiene al suscriptor aunque se vacíen las colecciones. Ya existe un propietario suscrito.
- **Pasos y límites** — Retirar el alta global individual. Desde el propietario avisar a las tarjetas visibles de mensajes, propuesta, detalle y alternativas una sola vez por referencia. Actualizar también PeriodLabel y PeriodOptions. No cambiar el tiempo de vida del VM ni introducir un bus de eventos.
- **Verificación** — Repetir conversaciones y reinicios con referencias débiles y recolección fuera del ámbito de creación. Comparar vivos y delegados antes y después. Cambiar ES/EN y verificar etiquetas, selección, ausencia de datos de A en B y actualizaciones en hilo UI.
- **Reversión** — Revertir el recorrido de notificación conjuntamente con la suscripción. Nunca dejar dos rutas activas.

<a id="l-16"></a>

### L-16 · Recuperar la compilación del banco diario

**TOOL-01 · LISTO · P2 · riesgo bajo · S · pruebas T P**
Independiente. Origen en `AUDITORIA.md:275-280`.

- **Código y consumidores** — `tools/DayPlanPerformance/DayPlanPerformance.csproj:8-12` y `tools/DayPlanPerformance/Program.cs:11-23`, `TA/DayPlanTestWorld.cs:99` Source y `TA/SyntheticPlaces.cs:5`.
- **Motivo del estado** — Falta el tipo usado por la fuente de lugares. Es una clase local sin dependencia de xUnit, como los archivos ya enlazados.
- **Pasos y límites** — Añadir un único Compile Include con Link a SyntheticPlaces.cs. Verificar el proyecto directamente y usar la compilación como comprobación local previa a la medición. Excluir cambios remotos de CI. No referenciar el ensamblado de pruebas, crear un proyecto ni generar las fuentes de QueryPerformance.
- **Verificación** — Comparar CS0246 antes con build exitoso después. Ejecutar el banco con salida temporal. Confirmar escenarios, muestras y contadores válidos. El tiempo obtenido no es una promesa de rendimiento de producción.
- **Reversión** — Retirar el enlace y su comprobación de compilación. No tocar los fixtures compartidos.

<a id="l-17"></a>

### L-17 · Eliminar lectura redundante al generar PIN

**M-05 · LISTO · P2 · riesgo bajo · S · pruebas A P**
Requiere L-08. Origen en `AUDITORIA.md:312`.

- **Código y consumidores** — `A/Pages/Admin/BuilderAccess.cshtml.cs:100-108` GenerateUniquePinAsync y `A/Services/AccessPinAvailability.cs:10-23`.
- **Motivo del estado** — La variable active se materializa y no se lee. La comprobación posterior vuelve a consultar y valida hashes de viajes, borradores y concesiones.
- **Pasos y límites** — Eliminar solo la materialización de la línea 102. No modificar generación aleatoria, protección criptográfica, límite de intentos ni comparadores.
- **Verificación** — Con interceptor local comparar comandos de un primer candidato disponible, sin registrar valores. Probar reservado, activo y pendiente. Medir el tiempo de hashes con N y 2N candidatos por separado. Mantener las comprobaciones de ADM-01.
- **Reversión** — Restituir la consulta aislada si aparece un efecto de seguimiento necesario reproducible.

<a id="l-18"></a>

### L-18 · Reutilizar la proyección de permisos sin cambiar decisiones

**M-01 · LISTO · P2 · riesgo bajo · S · pruebas A P**
Requiere L-06. Origen en `AUDITORIA.md:308`.

- **Código y consumidores** — `A/Services/UserEntitlementProjection.cs:8-35` Map, `A/Controllers/PlacesController.cs:50-63` y 77-110, `A/Services/ItineraryService.cs:225-263` y `A/Services/TravelAssistantFeedbackService.cs:95-136` CanAccessRecommendation.
- **Motivo del estado** — Las construcciones manuales repiten la misma proyección usada por MobileController, UsersController y planificación. El destino activo se resuelve con texto idéntico en dos rutas independientes.
- **Pasos y límites** — Fijar un instante por operación y pasar los elementos activos en el orden de cada consumidor a Map. Extraer la consulta idéntica en método privado de PlacesController. Hacer ambos cambios por separado en el lote. Mantener SQL, restricciones, orden y la diferencia de H-04. No agregar una capa de repositorios.
- **Verificación** — Extender EntitlementMappingCharacterizationTests más allá de los cuatro consumidores actuales. Comparar JSON y decisiones por endpoint con permisos vacíos, vencidos, múltiples y duplicados. Verificar búsqueda y detalle con viaje o concesión por defecto y recuento SQL sin aumento.
- **Reversión** — Volver a las proyecciones y consulta locales conservando los casos de paridad.

<a id="l-19"></a>

### L-19 · Compartir el cálculo de apertura

**M-02 · LISTO · P2 · riesgo bajo · S · pruebas A**
Independiente. Origen en `AUDITORIA.md:309`.

- **Código y consumidores** — `A/Services/DeterministicRecommendationRanker.cs:218-225` y 309-347, `A/Services/TravelRecommendationPlanningService.cs:466-470` y 786-829 IsOpenDuring.
- **Motivo del estado** — Hay 32 líneas significativas iguales. La decisión ante ausencia de horario es del consumidor.
- **Pasos y límites** — Extraer solo el bucle y parseo común como función interna pura en API. Dejar las guardas en los llamadores. Evitar otra dependencia, otro formato horario o mover esta lógica a Shared sin consumidor móvil.
- **Verificación** — Ampliar DeterministicRecommendationRankerTests y tests de planificación. Comparar resultados antes y después para vacío, sintaxis rota, turnos múltiples, apertura y cierre exactos, visita nocturna y culturas soportadas.
- **Reversión** — Restaurar las dos funciones privadas y retirar la llamada compartida manteniendo los tests de comportamiento.

## Contención operativa e identidad pendientes de decisión

<a id="l-20"></a>

### L-20 · Contener exposición histórica de estados

**SEC-01 · DECIDIR · P0 · riesgo crítico · L · pruebas G**
Independiente. Origen en `AUDITORIA.md:31-48`.

- **Código y consumidores** — `infra/terraform/main.tf:186-205` y 235-274, recursos PostgreSQL y Key Vault, entradas tfstate y tfstate-prev de los cuatro tfplan-travelcompanion-sub con sufijos vacío, -continue, -f1 y -free. `azure-pipelines.yml:298-344`.
- **Motivo del estado** — El índice aún incluye cuatro archivos. El informe comprobó campos sensibles en tres. La vigencia y las copias externas se desconocen. PRE-01 solo previene incorporaciones futuras.
- **Alcance si se habilita** — Con aprobación y operador identificado, restringir copias y artefactos, inventariar sin revelar valores, rotar y comprobar consumidores. Luego coordinar retirada del índice, control CI de rutas prohibidas y tratamiento de clones e historial. La contención no espera a PRE-01. No ejecutar desde Goal 3.
- **Verificación** — Revisar nombres seguidos en clon de control tras saneamiento y rechazo de un plan sintético en CI. Registrar solo referencia restringida a confirmación del responsable de rotaciones, cachés y retención.
- **Reversión** — La rotación y la reescritura no tienen reversión simple. Prever credenciales nuevas alternativas y copia restringida controlada por el operador. Nunca volver a publicar lo expuesto.

<a id="l-21"></a>

### L-21 · Separar identidad del viaje y PIN en todo el ciclo de importación

**SEC-02 · DECIDIR · P0 · riesgo alto · L · pruebas A P G**
Requiere L-02. Origen en `AUDITORIA.md:50-59`.

- **Código y consumidores** — `A/Services/TripWorkbookImportService.cs:176-239`, 540-551, 610-611, 645-646, 748 y 1574-1590 CreateTripExternalId, SourceSlug y CreateTripUserEmail, `A/Controllers/AuthController.cs:250-264` ToSessionDto, `A/Pages/Admin/TripImport.cshtml:50`.
- **Motivo del estado** — El ID y el correo incluyen la credencial. La vista también reenvía el libro en PreviewWorkbookBase64. `TA/AdminWorkbookImportPageTests.cs:29-30` lo presupone. La eliminación de texto visible de PRE-02 no resuelve los históricos.
- **Alcance si se habilita** — Tras decisión, documentar equivalencias y conflicto de identidades. Separar nuevas altas opacas, reemplazo de la vista previa y migración versionada de históricos, cada una con ensayo propio. Conservar reservas manuales, reimportación y vínculos. La revisión de trazas y renovación de PIN corresponde al operador de inmediato, independiente de PRE-02.
- **Verificación** — Importar XLSX sintético dos veces y otra vez tras cambio de PIN. Comparar claves, reservas y vínculos. Comprobar DTO, respuesta completa incluida carga oculta, campos persistidos y logs sin marcador recuperable. Verificar rechazo del PIN retirado, acceso legítimo y ausencia de colisiones.
- **Reversión** — Ensayar con copia sintética y mapa reversible de equivalencias protegido. Detener importaciones si falla el recuento. No restaurar PIN ni identificadores comprometidos.

## Hipótesis que necesitan reproducción

<a id="l-22"></a>

### L-22 · Intentar reproducir reapertura tras salir

**H-01 · VALIDAR · P1 · riesgo alto · M · pruebas M A N**
Requiere L-07. Origen en `AUDITORIA.md:295`.

- **Código y consumidores** — `M/Pages/AccountPage.xaml:75-77` y 128-140, `M/ViewModels/AccountViewModel.cs:111-175` SelectTripAsync, ArchiveTripAsync y VerifyEmailAsync, AuthSessionService.SaveIfCurrentAsync, `A/Services/EmailAccountService.cs:235-265`.
- **Motivo del estado** — SaveCoreAsync captura la invalidación al empezar el guardado. Falta demostrar el orden real respecto de salida, transferencia y navegación.
- **Ensayo y cambio condicionado** — Interponer una barrera después de la respuesta simulada del servidor y antes de devolverla al VM. Completar salida o login B y liberar. Si falla, proponer comparación de titular y generación antes de cada efecto y guardado condicional. No cambiar aún el flujo.
- **Verificación** — Probar selección, archivo actual y verificación, además de perder por completo el acuse con token viejo revocado. Contar escrituras, transferencias, cambios de pestaña y navegación. Evidencia con uno de ellos fuera de contexto confirma la carrera.
- **Reversión** — Quitar la barrera y los dobles locales. Conservar la regresión si se confirma.

<a id="l-23"></a>

### L-23 · Resolver si dos altas distintas pierden una revisión

**H-02 · VALIDAR · P1 · riesgo alto · M · pruebas A P**
Requiere L-06. Origen en `AUDITORIA.md:296`.

- **Código y consumidores** — `A/Services/ItineraryService.cs:19-24` y 183-209, `A/Data/TravelCompanionDbContext.cs:195-219` y 263, `A/Data/TripConcurrencyLock.cs:8-24` LockAsync.
- **Motivo del estado** — El índice cubre claves iguales. Una alta sin reemplazo no tiene la misma protección de lectura que un reemplazo.
- **Ensayo y cambio condicionado** — En PostgreSQL coordinar dos contextos que lean la misma revisión antes del guardado, con tarjetas válidas diferentes y claves distintas, evitando deduplicación por título o recomendación. Si ocurre pérdida, evaluar bloqueo y relectura dentro de transacción ya usados en TravelerItineraryService. No decidir por InMemory.
- **Verificación** — Verificar filas, señales, revisión final, resultados y reintentos. Repetir con misma clave como control y con otro viaje para descartar bloqueo global. Si no se alcanza la barrera, la prueba no resuelve la hipótesis.
- **Reversión** — Retirar interceptor y esquemas de prueba, sin cambiar la política de concurrencia.

<a id="l-24"></a>

### L-24 · Validar vencimiento de paquete con login vigente

**H-03 · VALIDAR · P1 · riesgo alto · M · pruebas S M N**
Independiente. Origen en `AUDITORIA.md:297`.

- **Código y consumidores** — `S/Dtos/UserEntitlementsDto.cs:5-21`, `S/ContentAccessPolicy.cs:5-19` y 30-51, `S/CalendarExchange.cs:24-45`, MobilePayloadNormalizer.Normalize, MapViewModel y TravelChatViewModel, `M/ViewModels/RecommendationDetailViewModel.cs:149-154`.
- **Motivo del estado** — El DTO lleva vencimiento y el calendario filtra por tiempo. El mapa y el asistente reciben listas previamente construidas. Falta aislar qué llega al renderizado desde caché.
- **Ensayo y cambio condicionado** — Preparar un único paquete con vencimiento controlado, guardar copia, retirar red y avanzar un reloj de prueba. Comparar mapa, chat, detalle y calendario. No cambiar fecha del sistema ni ampliar acceso.
- **Verificación** — Repetir con permiso alternativo activo, DTO anterior sin todos los datos, viaje distinto y rechazo en línea. Observar contenido y acciones además de flags. Si falla, proponer proyección por instante del calendario conservando reglas de titular.
- **Reversión** — Retirar reloj y copias sintéticas. Cualquier redefinición de elegibilidad pasa a DECIDIR.

<a id="l-25"></a>

### L-25 · Comprobar alcance de Paid sin paquetes

**H-04 · VALIDAR · P2 · riesgo medio · S · pruebas A S P**
Requiere L-18. Origen en `AUDITORIA.md:298`.

- **Código y consumidores** — `A/Services/RecommendationAccessQuery.cs:14-27` UnlockedFor, `S/ContentAccessPolicy.cs:30-51` IsRecommendationUnlocked, MobileController, PlacesController, TodayRecommendationService y YukuJapanRecommendationImportService.
- **Motivo del estado** — Las condiciones difieren con suscripción de destino y Paid sin paquetes. El importador de Japón asigna Free en la línea 404. Varios consumidores consultan instantáneas en memoria, además de posibles consultas EF.
- **Ensayo y cambio condicionado** — Construir esa combinación sintética y comprobar qué entradas admiten crearla. Probar predicados en memoria y en consulta relacional donde proceda. No cambiar niveles o filtros.
- **Verificación** — Cruzar Free, Paid, Subscription y AdminOnly con y sin paquete, permiso y destino. Si es alcanzable y diverge, elegir en DECIDIR entre impedir importación o unificar semántica. Si es imposible, documentar el invariante que la excluye.
- **Reversión** — Eliminar la muestra sintética conservando las pruebas de paridad.

<a id="l-26"></a>

### L-26 · Demorar la publicación de agenda en la UI

**H-05 · VALIDAR · P1 · riesgo alto · M · pruebas M N**
Requiere L-07. Origen en `AUDITORIA.md:299`.

- **Código y consumidores** — `M/Services/MobileBootstrapStore.cs:246-272`, 308-368 y 377-387 ReplaceScheduleAsync, RebindTripAsync, UpsertScheduleItemsAsync y ClearUserCacheAsync, `M/ViewModels/ScheduleViewModel.cs:2105-2115`.
- **Motivo del estado** — Los dos primeros delegados leen la fecha mutable al despachar. Upsert captura la fecha, pero también puede publicar tarde. No se reprodujo el intercalado.
- **Ensayo y cambio condicionado** — Con dispatcher controlable, detener el evento después de guardar. Limpiar o cambiar de viaje y liberar la UI. Probar los tres métodos con suscriptores de agenda y recordatorios. No introducir una cola de eventos nueva.
- **Verificación** — Comparar versión, fecha, usuario, viaje y número de notificaciones. Una notificación correcta en contexto estable, ninguna al invalidar. Si falla, valorar captura de fecha y revalidación de generación al despachar.
- **Reversión** — Retirar el dispatcher de prueba sin tocar el hilo UI del equipo.

## Cambios pendientes de decisión o de otra corrección

<a id="l-27"></a>

### L-27 · Proteger los originales ante lectura inválida

**DAT-01 · DECIDIR · P1 · riesgo alto · M · pruebas M N**
Independiente. Origen en `AUDITORIA.md:108-117`.

- **Código y consumidores** — `M/Services/OfflineCacheService.cs:48-122` GetAsync, 130-160 GetLocalizedCopiesAsync, 270-304 SaveEntryEncryptedAsync, 319-395 descifrado y claves. ExpenseStore, JournalStore y parciales, TripDocumentStore, ReservationDocumentLinkStore, OfflineMutationQueueService.
- **Motivo del estado** — El sobre fallido se pudo convertir a entrada v2 vacía. La pérdida efectiva al guardar es riesgo estático. El lector de copias localizadas también usa una ruta alternativa. Falta elegir recuperación y tratamiento de clave ausente.
- **Alcance si se habilita** — Primero separar ausencia, cancelación, formato antiguo válido y sobre ilegible en ambos lectores. Si hay sobre, impedir interpretar como texto tras fallo. Leer sin regenerar la clave. Luego proteger lecturas y escrituras personales bajo su bloqueo, separando caché descargable. No borrar originales, reescribir en masa ni cambiar cifrado sin autorización.
- **Verificación** — Usar el códec real con almacén de claves y sistema de archivos de prueba. Forzar fallo transitorio, clave ausente, etiqueta alterada, texto antiguo v1/v2, primer uso y cancelación. Intentar guardar otro elemento, reiniciar y comparar huella y mutaciones pendientes byte a byte. Probar concurrencia por clave, cuenta y viaje.
- **Reversión** — Desactivar el nuevo camino de escritura, conservar los originales cifrados y restaurar solo con clave verificada. No volver a convertir errores en datos vacíos.

<a id="l-28"></a>

### L-28 · Definir precedencia del consentimiento y cola

**CTA-02 · DECIDIR · P1 · riesgo alto · M · pruebas M A N**
Requiere L-05. Origen en `AUDITORIA.md:88-95`.

- **Código y consumidores** — `M/ViewModels/AccountViewModel.cs:33-62` y 215-227 PersistAnalyticsConsentAsync, `M/Services/TravelCompanionApiClient.cs:231-236`, `M/Services/ProductAnalyticsQueueService.cs:84-96` y OfflineCacheService.GetPath, `A/Services/ProductAnalyticsService.cs:33-86`.
- **Motivo del estado** — La UI ignora el resultado y carga el valor remoto. La eliminación de la cola alcanza el idioma actual. AppResources.resx y AppResources.es.resx en 216 hablan de anonimato pese a identificadores persistidos.
- **Alcance si se habilita** — Tras acordar precedencia, guardar última intención por titular, serializar los PUT y evitar que lecturas antiguas la sustituyan. Bloquear emisión antes de limpiar todas las copias del titular. Precisar el texto ES/EN. No alterar medición operativa ni migrar colas implícitamente.
- **Verificación** — Probar ambas transiciones, 500, cambio rápido, dos dispositivos, otro idioma, cierre y login B. Comprobar valor persistido y cantidad de eventos de comportamiento enviados y aceptados antes, mientras haya negativa y después del acuse.
- **Reversión** — Conservar toda negativa pendiente, detener envíos y retirar el conciliador. No reconstruir eventos ya eliminados.

<a id="l-29"></a>

### L-29 · Definir qué sincroniza cada modalidad gratuita

**ACC-01 · DECIDIR · P1 · riesgo alto · M · pruebas A P M N**
Requiere L-04. Origen en `AUDITORIA.md:128-137`.

- **Código y consumidores** — `A/Middleware/FreePreviewSessionGuardMiddleware.cs:8-77` IsAllowedFreePreviewPath, `A/Services/AccessGrantPolicy.cs:34-41`, JournalController, JournalFreeEntriesController, ExpensesController y sus servicios, OfflineSyncCoordinator.
- **Motivo del estado** — La sonda de middleware recibió 403 para tres GET con viaje y dejó pasar preparación. Las pruebas directas de servicio no atraviesan la guardia. La funcionalidad básica y la sincronización remota requieren distinción de producto.
- **Alcance si se habilita** — Especificar una matriz por verbo y recurso. Si se permite, enumerar rutas exactas de diario de actividad, entradas libres, gastos, ajustes y cotización. Mantener dueño, viaje vigente, capacidades y exclusiones premium. Si se elige uso local, informar al usuario y no programar envíos imposibles. No abrir el prefijo completo.
- **Verificación** — HTTP real en proceso con Free persistente y temporal, sin viaje, propio, vencido, ajeno, Builder, lectura y curado. GET, PUT, DELETE de entradas libres, ajustes, tasa, desglose y exportación. Comparar cola, códigos, filas y sincronización tras reanudación. No aceptar un 204 testigo como éxito funcional.
- **Reversión** — Restablecer la lista restrictiva y conservar pendientes para conciliación. No eliminar datos que hayan sincronizado.

<a id="l-30"></a>

### L-30 · Distinguir sesión inválida y denegación de capacidad

**ACC-02 · DECIDIR · P1 · riesgo alto · M · pruebas M A N**
Requiere L-07, L-22, L-27. Origen en `AUDITORIA.md:139-147`.

- **Código y consumidores** — `M/Services/MobileSyncStateStore.cs:147-159` CheckCoreAsync, ApiCallResult.FromStatusCode, `M/Pages/ExpensesPanel.cs:240-272` PremiumAsync, `M/Services/ExpenseStore.cs:154-175` y 253-255, `A/Controllers/ExpensesController.cs:11-16`.
- **Motivo del estado** — El resultado de sesión se reduce a fallo de red y la negativa de exportación solo vive en la pantalla. La API diferencia expense_pass_required. Otros 403 pueden corresponder solo a una operación.
- **Alcance si se habilita** — Acordar qué prueba restituye acceso. Invalidar la sesión actual solo ante 401 de identidad. Guardar la denegación mínima por titular y viaje para el pase confirmado. Conservar borradores, ignorar respuestas antiguas, distinguir 5xx y timeout. No aplicar logout global a cualquier 403.
- **Verificación** — Reproducir exportación denegada, modo avión, reinicio y desglose. Luego revalidar positivamente. Probar 401 en activación, 403 genérico, 5xx, respuesta de A cuando está B, Free y BuilderReadOnly. Extender ExpenseStoreTests. Comparar capacidades en memoria y disco.
- **Reversión** — Mantener denegaciones vigentes al retirar el mecanismo nuevo. Solicitar verificación positiva sin borrar el libro ni restaurar un pase revocado.

<a id="l-31"></a>

### L-31 · Identificar un alta manual a través de reintentos

**ITI-02 · DECIDIR · P1 · riesgo alto · M · pruebas M A P N**
Requiere L-27. Origen en `AUDITORIA.md:162-178`.

- **Código y consumidores** — `M/ViewModels/ItineraryItemEditorViewModel.cs:528-635` SaveAsync y CancelAsync, `M/Services/TravelCompanionApiClient.cs:900-908`, `S/Dtos/ItineraryBuilderDtos.cs:39-61`, `A/Services/TravelerItineraryService.cs:25-54` y 117-149.
- **Motivo del estado** — Cada pulsación cambia la clave. El servidor comprueba repetición antes de revisión. Tras confirmar n+1 y perder el acuse, el reintento recibe 409, adopta la revisión y otra confirmación puede duplicar. Falta acordar la supervivencia de la intención tras muerte del proceso.
- **Alcance si se habilita** — Mantener por alta una clave ligada a titular, viaje y formulario. Renovar tras éxito o edición material, conservar en el diálogo de solapamiento. Separar edición y creación. No adoptar revisión nueva en PATCH sin conciliación ni navegar al salir. No activar reintentos generales de POST. Reutilizar la búsqueda por clave ya existente. Una intención activa debe mantener su clave original cuando la respuesta es desconocida. Antes de generar otra clave tras editar, conciliar el resultado incierto con el servidor.
- **Verificación** — Interrumpir después del commit en PostgreSQL. Reintentar dos veces con reinicio, reanudación, doble toque, cancelación antes y después, sesión expirada y cambio de viaje. Verificar revisión, filas y formulario. Distinguir otra alta deliberadamente igual, solapamiento real y edición externa. Mantener clientes antiguos.
- **Reversión** — Suspender envío y conservar toda intención pendiente hasta reconciliar. Desactivar el registro nuevo sin generar una clave distinta para la misma operación incierta.

<a id="l-32"></a>

### L-32 · Unificar devoluciones en vivo y reproceso

**COM-01 · DECIDIR · P1 · riesgo alto · M · pruebas A P**
Requiere L-04. Origen en `AUDITORIA.md:182-189`.

- **Código y consumidores** — `A/Controllers/StoreNotificationsController.cs:41-113` y 144-173 RevokeAsync, `A/Services/StoreNotificationProcessingWorker.cs:31-60` ProcessBatchAsync, `A/Services/StorePurchaseService.cs:306-328` y 362-382.
- **Motivo del estado** — El reproceso ordinario puede interpretar ausencia de evidencia como éxito. RevokeAsync puede retornar por revocación ya guardada antes de invalidar sesiones. Aplicarlo automáticamente a pendientes históricos tiene efectos reales sobre acceso.
- **Alcance si se habilita** — Una vez acordada la frontera histórica, compartir un único manejador interno de recibos autenticados con el receptor. Conservar firma, proveedor, entorno y marcador previo. Garantizar que una repetición complete los efectos faltantes sin repetir analítica ni invalidar sesiones nuevas indebidamente. No cambiar verificación de compra, estado de ventas ni emitir reembolsos.
- **Verificación** — Con proveedor falso, simular REFUND, REVOKE y anulación Google, caída tras guardar recibo y entre revocar y cerrar sesiones, reinicio sin reentrega, compra posterior y duplicados. Probar que una firma inválida no produce efectos. Verificar pases, sesiones, marcadores y eventos.
- **Reversión** — Detener el reproceso y conservar recibos. Revertir el manejador sin reactivar pases o sesiones. Los efectos aplicados requieren conciliación, no una reversión automática.

<a id="l-33"></a>

### L-33 · Guardar acuses e intentos fuera del seguimiento limpiado

**COM-02 · DIFERIDO · P1 · riesgo alto · M · pruebas A P**
Requiere L-32. Origen en `AUDITORIA.md:191-198`.

- **Código y consumidores** — `A/Data/DbExecutionStrategy.cs:9-27` ExecuteAsync, `A/Services/StoreNotificationProcessingWorker.cs:31-60`, `A/Controllers/StoreNotificationsController.cs:56-60` y 112-140.
- **Motivo del estado** — Clear separa recibos antes de actualizar la marca. Sellar ahora podría hacer permanente una devolución omitida. Reactivar solo tras COM-01 probado y aprobado.
- **Alcance si se habilita** — Actualizar por clave y condición de pendiente en un contexto limpio tras procesar. Cubrir receptor y worker. No quitar Clear globalmente. Separar la exclusión de efectos concurrentes de la mera escritura condicional del acuse. Si obliga a esquema o mecanismo de reserva nuevo, pasar a DECIDIR.
- **Verificación** — Npgsql con reintentos, 26 recibos, dos ciclos, uno pendiente, éxito, fallo y dos ejecutores simultáneos. Comprobar marcas, contador, alerta al umbral y último recibo, sin duplicar efectos ni registrar cuerpos sensibles.
- **Reversión** — Suspender consumidor y conservar el estado confirmado. Revertir el escritor, nunca poner a cero en bloque las marcas históricas.

<a id="l-34"></a>

### L-34 · Resolver compras interrumpidas sin adivinar la cuenta

**COM-03 · DECIDIR · P1 · riesgo alto · M · pruebas M A N**
Independiente. Origen en `AUDITORIA.md:200-207`.

- **Código y consumidores** — `M/Platforms/Android/Services/NativeStorePurchaseService.cs:50-55` y 131-139 ToEvidence, `M/ViewModels/PaywallViewModel.cs:279-306` y 337-377, `M/Services/StorePurchaseRecoveryService.cs:32-63` y 93-129 EvidenceMatches, `A/Services/StorePurchaseService.cs:196-207`.
- **Motivo del estado** — El escritor no entrega identificador en la raíz y los lectores no exploran originalJson. Cuando hay un solo recibo se puede elegir pese a una contradicción. `TM/StorePurchaseRecoveryContextTests.cs:38-55` espera compatibilidad con evidencia única.
- **Alcance si se habilita** — Definir el tratamiento legado. Reutilizar un lector móvil por formato para ambas vías, con cuenta explícita y lectura del JSON anidado. Conservar JWS, verificador del servidor, orden de finalización y control de sesión. Sin cambios de contrato, claves, compras ni proveedores reales.
- **Verificación** — Simular dos recibos en formato real saneado, evidencia ajena única, antigua sin cuenta, JWS y cuenta cambiada durante la espera. Verificar intención, pase y finalización solo tras confirmación. Probar restauración en Android e iOS con dobles.
- **Reversión** — Volver a lector compatible manteniendo el rechazo de contradicciones. Conservar intentos sin finalizar para revisión.

<a id="l-35"></a>

### L-35 · Unificar enlaces personales sin resucitar eliminaciones

**DAT-02 · DECIDIR · P2 · riesgo alto · M · pruebas M N**
Requiere L-27. Origen en `AUDITORIA.md:119-126`.

- **Código y consumidores** — `M/Services/ReservationDocumentLinkStore.cs:9-57` GetAsync y SetAsync, `M/Services/OfflineCacheService.cs:130-160` y 205-225, TripDocumentStore, ScheduleItemDetailViewModel, ScheduleViewModel y TomorrowOverviewPage.
- **Motivo del estado** — El índice de documentos es neutral y document-links no. Las listas antiguas carecen de marca de eliminación por enlace. No se puede deducir si una ausencia equivale a borrar.
- **Alcance si se habilita** — Tras aprobación, leer todas las copias del titular y viaje, generar propuesta neutral como en TripPreparationOrganizerStore, verificarla antes de cambiar de lector y tratar conflictos explícitamente. No fusionar automáticamente ausencias ni duplicar archivos.
- **Verificación** — Probar dos copias divergentes, adjunto ausente, vínculo a URL, vincular, cambiar idioma, reiniciar, quitar y regresar al idioma inicial. Repetir migración tras interrupción y con otra cuenta. Comprobar detalle, Hoy y Mañana.
- **Reversión** — Conservar originales hasta verificar equivalencias y evitar que el retorno al lector antiguo resucite eliminaciones. Ensayar antes con datos sintéticos.

<a id="l-36"></a>

### L-36 · Decidir conservación de versiones tras la baja

**H-06 · DECIDIR · P2 · riesgo alto · M · pruebas A P**
Independiente. Origen en `AUDITORIA.md:300`.

- **Código y consumidores** — `A/Services/YukuTripSyncService.cs:75-83` y 121-124 SnapshotJson, `A/Services/YukuTripJson.cs:119-133`, `A/Services/EmailAccountService.cs:316-412` DeleteAccountAsync, `A/Data/TravelCompanionDbContext.cs:755-761`.
- **Motivo del estado** — Se archiva el viaje y la cascada requiere borrado físico. La existencia de información residual es plausible. Falta el criterio de conservación, no se presume obligación legal.
- **Alcance si se habilita** — Prueba mínima antes de diseñar nada. Publicar dos versiones ficticias con y sin código, borrar cuenta y releer con otro contexto. Si persiste detalle y se aprueba anonimizar, separar identidad, versión mínima y contenido. No ejecutar purgas.
- **Verificación** — Comprobar SnapshotJson, denegación de lectura y reenvío de una versión anterior. Registrar solo campos presentes, sin contenido. Si no queda dato, cerrar la hipótesis con esa evidencia.
- **Reversión** — Cancelar el ensayo y retirar datos sintéticos. Antes de cualquier anonimización irreversible exigir validación de retención y reversión ensayada en copia.

<a id="l-37"></a>

### L-37 · Definir la franja inferida cuando falta clave

**M-03 · DECIDIR · P2 · riesgo medio · M · pruebas S M A N**
Independiente. Origen en `AUDITORIA.md:310`.

- **Código y consumidores** — `S/Dtos/TripScheduleDto.cs:55-56` EffectivePeriodKey, `S/CalendarExchange.cs:100-104` y 234, ScheduleTodaySectionViewModel, `M/ViewModels/ItineraryItemEditorViewModel.cs:225-231` y 544-563, `A/Services/TripPlanEditorModels.cs:5-22` TripPlanPeriods.
- **Motivo del estado** — Existen cortes 05/12/15/20, editor desde 19 y bloques editoriales desde 09/12/14:30/18:30. Los rótulos en español se convierten en claves.
- **Alcance si se habilita** — Solo si se acuerda una regla común, compartir en Shared una función pura de inferencia para clientes que carecen de clave. Mostrar rótulos localizados y seleccionar por clave. Conservar horarios editoriales, selecciones explícitas e históricos. Mantener el tratamiento de claves de ItineraryService, TripWorkbookImportService y TripPlanEditorService. Si divergen por diseño, preservar la inferencia local de cada flujo.
- **Verificación** — Comparar 04:59, 14:45, 18:45, 19:30 y 20:00 en ES y EN, importación de Excel y calendario, alta y edición, con y sin clave. Ninguna reserva existente debe cambiar de bloque.
- **Reversión** — Restituir la inferencia por consumidor sin reescribir datos o claves.

<a id="l-38"></a>

### L-38 · Eliminar la dependencia de texto para conflictos

**EXT-01 · DECIDIR · P1 · riesgo medio · S · pruebas A S M**
Requiere L-06. Origen en `AUDITORIA.md:374`.

- **Código y consumidores** — `S/Dtos/TravelChatDtos.cs:152-169`, `A/Services/ItineraryService.cs:83-87` y `M/ViewModels/TravelChatViewModel.cs:1292-1296`.
- **Motivo del estado** — El VM busca una frase española. El contrato de error es público. Esta mejora opcional no es condición para restringir el viaje con ITI-01.
- **Alcance si se habilita** — Si se aprueba, definir códigos estables opcionales y emitirlos primero en servidor. El móvil usa el código conocido y conserva compatibilidad con mensajes anteriores. No cambiar rutas, códigos HTTP ni obligatoriedad de campos.
- **Verificación** — Probar cliente anterior con servidor nuevo, cliente nuevo con respuesta anterior, código ausente o desconocido, mensaje traducido y conflictos de ambos tipos. Comparar navegación, revisión y estado del formulario.
- **Reversión** — Revertir primero al lector tolerante y después retirar la emisión opcional solo si ningún cliente exige el campo.

## Mediciones y comprobaciones pendientes

<a id="l-39"></a>

### L-39 · Medir consultas en el ciclo de avisos

**M-07 · VALIDAR · P2 · riesgo medio · M · pruebas W P**
Requiere L-09. Origen en `AUDITORIA.md:314`.

- **Código y consumidores** — `W/Services/TravelNotificationScheduler.cs:28-65` EnqueueUpcomingScheduleRemindersAsync y 106-146, 163-185 DispatchDueNotificationsAsync.
- **Motivo del estado** — Hay AnyAsync por candidato y consulta de reserva por aviso pese al lote de dispositivos. El emisor simulado da el envío por hecho. Se desconoce la pendiente real del coste y el comportamiento con dos réplicas.
- **Ensayo y cambio condicionado** — Instrumentar por ciclo antes de agrupar. Si escala con candidatos, probar precarga de claves y reservas solo del lote con la misma instantánea de tiempo, índice y dueño. Excluir entrega real, cambios del modelo y garantías distribuidas.
- **Verificación** — Comparar SQL, duración y memoria con N y 2N. Fijar hora, archivados, dispositivos múltiples, revocación y cancelación. Usar emisor falso con barrera en dos réplicas y contar intentos y efectos. Si se duplican, bloquear push real y decidir coordinación por separado.
- **Reversión** — Retirar la precarga y la instrumentación. Conservar L-09 y los datos de prueba aislados del emisor real.

<a id="l-40"></a>

### L-40 · Cuantificar el coste de catálogo y mapa

**M-08 · VALIDAR · P2 · riesgo medio · M · pruebas A M N**
Independiente. Origen en `AUDITORIA.md:315`.

- **Código y consumidores** — `A/Controllers/MobileController.cs:83-118`, `A/Services/SupabasePlaceSource.cs:26-87`, `A/Services/PlaceCatalog.cs:17-24`, `A/Controllers/PlacesController.cs:111-182` y `M/ViewModels/MapViewModel.cs:347-384`, 459-498 vía `M/Services/TravelCompanionApiClient.cs:714-720` y 950-952.
- **Motivo del estado** — La instantánea dura una petición. La versión puede costar una lectura remota antes del 304 y Places combina y puntúa antes del corte. El ahorro de red móvil no determina el coste del origen.
- **Ensayo y cambio condicionado** — Contar operaciones en un origen falso. Si domina la pertenencia repetida, ensayar un conjunto con la misma igualdad sin enumerarlo para ordenar. Evaluar por separado paginación existente si preserva la selección global. Excluir caché global y cambios de contrato.
- **Verificación** — Medir filas, bytes en ambos saltos, asignaciones y p95 para entrada fría, 304, invalidación y N/2N lugares. Comparar IDs y orden con empates, retirada de contenido, cambio de pase, origen caído y reintento.
- **Reversión** — Deshacer la optimización local y repetir el corpus de paridad con el origen simulado.

<a id="l-41"></a>

### L-41 · Medir la espera bajo bloqueo al recalcular gastos

**M-09 · VALIDAR · P2 · riesgo alto · M · pruebas A P**
Independiente. Origen en `AUDITORIA.md:316`.

- **Código y consumidores** — `A/Services/ExpenseService.cs:78-109` SaveSettingsAsync, `A/Services/ExpenseRateService.cs:15-35` y `A/Program.cs:161-165`.
- **Motivo del estado** — Las tarifas se esperan dentro del bloqueo. Caché por par y fecha y límite por llamada de cinco segundos atenúan parte del coste. Falta comparar claves distintas.
- **Ensayo y cambio condicionado** — Instrumentar la transacción y contar peticiones. Solo si se repiten llamadas, agrupar por clave. Ensayar obtención previa únicamente si sigue dominando la espera y se pueden revalidar datos y revisión al tomar el bloqueo. Excluir cambios monetarios y reducción de garantías.
- **Verificación** — Comparar N/2N con caché fría y caliente, fechas repetidas y distintas, proveedor falso lento o fallido y segundo escritor coordinado. Medir llamadas, tiempo bajo bloqueo y p95. Verificar importes, revisión, cancelación, pérdida de acuse y repetición.
- **Reversión** — Restaurar el orden transaccional anterior y retirar instrumentación. Descartar cada variante que debilite la validación.

<a id="l-42"></a>

### L-42 · Medir duplicación de miniaturas en el diario

**M-10 · VALIDAR · P2 · riesgo medio · M · pruebas M N**
Independiente. Origen en `AUDITORIA.md:317`.

- **Código y consumidores** — `M/Services/JournalMedia.cs:7-31` NormalizeBytesAsync, `M/Platforms/Android/JournalMedia.Android.cs:5-35`, `M/Services/JournalStore.cs:361-366` y 425-451, `M/Services/JournalStore.DraftPhotos.cs:10-27`. Consumidores en `M/Pages/JournalPage.xaml:32-79` y `M/ViewModels/JournalViewModel.cs:198-240`.
- **Motivo del estado** — Fuera de Android se pasan los mismos bytes a ambas cargas cifradas. Android ya reduce a 512 px. Falta medir el coste y la compatibilidad nativos.
- **Ensayo y cambio condicionado** — Comparar con Android como control. Si compensa, probar miniatura nativa de hasta 512 px para fotos nuevas en cada plataforma afectada. Excluir migración, cambios del original, biblioteca adicional y sustitución de la lista virtualizada.
- **Verificación** — En iOS, Mac Catalyst y Windows, probar imágenes sintéticas mayores y menores de 512 px giradas, borrador, lectura antigua, desplazamiento, denegación y cancelación. Registrar bytes en disco, pico de memoria y p95 de presentación antes y después.
- **Reversión** — Restaurar el productor anterior. Mantener el lector del formato compatible y no reescribir originales.

<a id="l-43"></a>

### L-43 · Evitar lecturas reiteradas en Mañana si son relevantes

**M-11 · VALIDAR · P2 · riesgo medio · S · pruebas M N**
Requiere L-27. Origen en `AUDITORIA.md:318`.

- **Código y consumidores** — `M/Pages/TomorrowOverviewPage.cs:137-152` LoadAsync, `M/Services/ReservationDocumentLinkStore.cs:9-18` y `M/Services/TripDocumentStore.cs:152-158` ExistsAsync.
- **Motivo del estado** — Se consulta antes de deduplicar. ExistsAsync comprueba lista y carga no nula. Esa condición por sí sola no acredita integridad del contenido.
- **Ensayo y cambio condicionado** — Contar aperturas y descifrado. Si hay coste, ensayar un mapa local a la carga por ID y ámbito con comprobación final de vigencia. No persistir resultados ni compartir entre cuentas. Separar anomalías de lectura en DAT-01.
- **Verificación** — Comparar lecturas, bytes descifrados y p95 con adjuntos comunes y distintos, faltantes, cifrado ilegible y cambio de viaje durante la espera. Exigir aviso para ilegibles según L-27 y ningún resultado del contexto saliente.
- **Reversión** — Quitar la deduplicación temporal, conservar la detección de errores de L-27.

<a id="l-44"></a>

### L-44 · Comprobar el ciclo de vida del CSV compartido

**EXT-04 · VALIDAR · P2 · riesgo medio · S · pruebas M N**
Independiente. Origen en `AUDITORIA.md:364`.

- **Código y consumidores** — `M/Pages/ExpensesPanel.cs:263-269` rama export y `M/Services/SessionLogoutService.cs:76-91` ResetContentCoreAsync.
- **Motivo del estado** — Se verifica contexto antes y después de escribir en una ruta fija de caché. No hay prueba de que una aplicación ajena pueda leerla ni de cuándo termina de leer el receptor elegido.
- **Ensayo y cambio condicionado** — Usar un receptor de prueba local de lectura diferida, sin datos reales. Si hay colisión, probar nombre único por entrega y limpieza segura al expirar. Excluir cambios de permisos y borrado antes de que termine el uso legítimo.
- **Verificación** — Con dos cuentas ficticias, retrasar lectura, cambiar sesión tras escribir, cancelar, exportar otra vez y reiniciar. Contrastar contenido sintético, archivos residuales y posibilidad de reabrir por plataforma.
- **Reversión** — Retirar la variante y limpiar solo las exportaciones del ensayo.

<a id="l-45"></a>

### L-45 · Verificar desplazamientos de página extremos

**EXT-05 · VALIDAR · P2 · riesgo medio · S · pruebas A P**
Independiente. Origen en `AUDITORIA.md:380`.

- **Código y consumidores** — `A/Controllers/Pagination.cs:6-45` TryCreate y ToPagedResultAsync, `A/Controllers/DestinationsController.cs:34` y `A/Controllers/PackagesController.cs:40`.
- **Motivo del estado** — El tamaño está limitado a 100 y la página tiene mínimo. Skip multiplica enteros. La respuesta efectiva depende de la entrada, la consulta y el proveedor.
- **Ensayo y cambio condicionado** — Ejecutar sobre pocas filas con orden y empates conocidos. Si falla, calcular en long y devolver colección vacía con metadatos actuales cuando el inicio supera el total. Excluir límites nuevos o cambios de error público sin decisión.
- **Verificación** — Comparar página 1, última, posterior, int.MaxValue y ambos lados del umbral de desborde para tamaños 1 y 100. Probar 0 y 101 como tamaños inválidos y repetir contra PostgreSQL. Revisar orden y totales en ambos endpoints.
- **Reversión** — Quitar la variante aritmética. Mantener el caso de caracterización del proveedor.

<a id="l-46"></a>

### L-46 · Distinguir cancelación del solicitante de indisponibilidad de IA

**EXT-06 · VALIDAR · P2 · riesgo medio · S · pruebas A**
Requiere L-03. Origen en `AUDITORIA.md:381`.

- **Código y consumidores** — `A/Services/OpenAiTravelModelClient.cs:32-96` CreateStructuredResponseAsync y `A/Services/TravelChatService.cs:737-773` CreateModelResponseAsync.
- **Motivo del estado** — Ambas capas capturan excepciones y existe respuesta alternativa. La propagación del token no demuestra si llega a escribirse o registrarse algo tras cancelar.
- **Ensayo y cambio condicionado** — Bloquear cliente falso y cancelar en cada frontera. Si se observa continuación, propagar OperationCanceledException cuando el token del solicitante esté cancelado en ambas capturas. Conservar degradación para timeout interno y modelo ausente. Sin red, configuración de proveedor ni cambio de modelo.
- **Verificación** — Medir llamadas posteriores, escrituras y trazas con cancelación previa, durante espera, timeout ajeno, fallo y éxito. Verificar límites de entrada y ausencia del mensaje o respuesta privados en diagnósticos.
- **Reversión** — Revertir solo los filtros de excepción conservando la minimización de L-03.

<a id="l-47"></a>

### L-47 · Comprobar la cola heredada durante un relevo de sesión

**EXT-07 · VALIDAR · P1 · riesgo alto · M · pruebas M A N**
Requiere L-07. Origen en `AUDITORIA.md:372`.

- **Código y consumidores** — `M/Services/OfflineMutationQueueService.cs:39-92` EnqueueSaveItineraryItemAsync y 95-209 ReplayPendingAsync, `M/Services/OfflineSyncCoordinator.cs:54-70`.
- **Motivo del estado** — No se vio productor C# actual. El consumidor aún recibe un token al arrancar, filtra por sesión por elemento y serializa con bloqueo. Falta reproducir el cambio durante el recorrido.
- **Ensayo y cambio condicionado** — Preparar cola antigua sintética con dos usuarios. Si falla, capturar identidad, viaje y versión al empezar, revalidar antes de enviar y al actualizar la cola, conservando pendientes no procesados. Excluir eliminación del lector, formato nuevo y creación de una cola general.
- **Verificación** — Pausar HTTP en el primer elemento, cambiar viaje o salir y entrar con la otra cuenta, perder acuse, cancelar y reanudar. Comparar sujeto observado por el doble, claves, reservas y estado por ámbito al releer tras reinicio.
- **Reversión** — Deshacer la guarda experimental conservando la cola sin transformaciones. No rehabilitar un cruce de cuentas reproducido.

## Simplificaciones diferidas

<a id="l-48"></a>

### L-48 · Conservar las variantes de distancia hasta que haya un cambio común

**M-04 · DIFERIDO · P3 · riesgo medio · S · pruebas S M A**
Independiente. Origen en `AUDITORIA.md:311`.

- **Código y consumidores** — `S/ScheduleReviewAnalyzer.cs:292-302`, `A/Controllers/RecommendationsController.cs:122-136`, `A/Services/DeterministicRecommendationRanker.cs:368-386`, `A/Services/FreeMapPreviewService.cs:142-157`, `A/Services/TodayRecommendationService.cs:806-818`, `A/Services/TravelChatService.DayPlanning.cs:543-549`, `M/Services/StraightLineDistanceCache.cs:19`, `M/ViewModels/MapViewModel.cs:791-809` y `M/ViewModels/ScheduleViewModel.cs:1760-1773`.
- **Motivo del estado** — `TA/DistancePolicyCharacterizationTests.cs:14-37` distingue 111,195 de 111,19. Unificar redondeo o radio puede alterar recomendaciones. Hoy el coste de coordinación supera el ahorro.
- **Alcance si se habilita** — Reabrir al cambiar varias fórmulas compatibles. Caracterizar primero y compartir solo cálculo bruto en Shared si evita divergencia. Excluir cachés, presentación, umbrales y diferencias intencionales.
- **Verificación** — Comparar salidas exactas de cada consumidor, orden, polos, antimeridiano, mismo punto, antípodas y empates antes y después. Descartar si altera una selección.
- **Reversión** — Restituir fórmulas locales, sin tocar datos ni claves de caché.

<a id="l-49"></a>

### L-49 · Comprobar el uso real de la línea temporal secundaria

**M-06 · DIFERIDO · P3 · riesgo medio · S · pruebas M N**
Independiente. Origen en `AUDITORIA.md:313`.

- **Código y consumidores** — `M/ViewModels/ScheduleViewModel.cs:78`, 159-163, 477, 885, 1258-1273, 1345, 1386-1388 SelectedTimelineItems, `M/ViewModels/ScheduleTimelineItemViewModel.cs:6-40` y `M/Pages/SchedulePage.xaml:291` TodaySections.
- **Motivo del estado** — La búsqueda muestra recuentos en telemetría. Bindings dinámicos o externos no están descartados y no hay medición de coste.
- **Alcance si se habilita** — Reabrir con perfil de cambios de día. Buscar referencias compiladas y dinámicas. Si no existen, ensayar recuento directo. Mantener la propiedad pública. Cualquier eliminación o cambio de semántica pública debe volver a DECIDIR.
- **Verificación** — Comparar asignaciones, repintado, elementos, métricas y selección por día con listas vacías y extensas, navegación repetida y Release. Si hay consumidor o no mejora, conservar.
- **Reversión** — Restaurar el cálculo y la colección actuales.

<a id="l-50"></a>

### L-50 · Mantener separados los almacenes de caché

**EXT-02 · DIFERIDO · P3 · riesgo bajo · S · pruebas M**
Independiente. Origen en `AUDITORIA.md:335`.

- **Código y consumidores** — `M/Services/MobileDiscoverStore.cs:213-245` y `M/Services/MobileBootstrapStore.cs:397-429` NormalizeCacheScope, IsScopeMatch y CaptureContext.
- **Motivo del estado** — Coinciden 27 líneas significativas pero cada almacén tiene generación propia. No hay divergencia demostrada.
- **Alcance si se habilita** — Cuando cambien ambas reglas, probar una función interna pura para normalizar destino y comparar ámbito. Excluir un almacén base, claves nuevas, captura compartida, generaciones, escritura e invalidación.
- **Verificación** — Comparar auto, nulos, espacios, mayúsculas, ES/EN, anónimo, otra cuenta y viaje, alternancia de idioma y respuesta retrasada tras invalidar solo uno.
- **Reversión** — Restaurar funciones privadas sin purgar cachés.

<a id="l-51"></a>

### L-51 · Conservar paridad entre fichas de paquetes

**EXT-03 · DIFERIDO · P3 · riesgo medio · S · pruebas A P**
Independiente. Origen en `AUDITORIA.md:336`.

- **Código y consumidores** — `A/Controllers/PackagesController.cs:58-78` ToDto y `A/Controllers/MobileController.cs:655-675` ToPackageDto, consumidores del listado y arranque.
- **Motivo del estado** — El mapeo se parece y trabaja con entidades materializadas. La nulabilidad del usuario y las consultas de entrada merecen pruebas propias. No hay fallo funcional confirmado.
- **Alcance si se habilita** — Reabrir al cambiar ambas fichas. Congelar JSON y SQL. Si hay equivalencia, compartir mapeo privado al ensamblado con usuario opcional. Excluir traducción nueva de EF, cambios de filtros y reglas de desbloqueo.
- **Verificación** — Comparar ambos resultados con y sin pase, expirado, suscripción de otro destino, paquete directo y anónimo donde se admita. Medir comandos PostgreSQL y orden frente al original.
- **Reversión** — Restaurar ambos mapeos con las pruebas de paridad.

## Guía de pruebas del Goal 3

### Lo comprobado y sus límites

- **Ejecutado al preparar la auditoría** (AUDITORIA.md, líneas 455–530). SDK 10.0.401 y PostgreSQL 17.10 temporal. Release con analizadores de API, Shared y worker sin errores ni advertencias. En xUnit pasaron 109 casos de Shared, 740 de Mobile y 607 de API. Hubo un caso omitido por faltar una exportación privada de Yuku y un caso aprobado sin abrir el libro opcional en `TA/BilingualCatalogTests.cs:71-79`. No acceder a esas fuentes. Las sondas de CTA-01, ACC-01 y DAT-01 comprobaron respectivamente relectura, paso por middleware y deserialización en memoria. Faltan HTTP completo, almacenamiento nativo y sus fallos.
- **Plataformas en esa ejecución**. Android Release compiló con 206 XC0025. Windows Release con 244 advertencias, incluidas 36 MVVMTK0045 y 2 CS0169. La configuración Android evaluó recorte parcial y AOT perfilado. No acredita ejecución nativa ni publicación con Native AOT. Apple bloqueado por NU1101 de las referencias iOS y Mac Catalyst net10.0_26.0 y por falta de Mac con Xcode. No se usaron dispositivos.
- **Otras verificaciones previas**. DayPlanPerformance falló con CS0246. QueryPerformance requiere fuentes de otra revisión generadas por `scripts/measure-query-performance.ps1`. La ausencia de esa preparación no prueba un defecto. Terraform fmt y validate, sintaxis de scripts y tres pruebas sintéticas de `docs/tools` pasaron. No se ejecutaron despliegues, siembras externas, CI remota ni auditoría NuGet en línea.
- **Ejecutado en el Goal 2**. Lectura de instrucciones, auditoría y código, contraste de consumidores, huella y Git, revisión de referencias, correspondencia de IDs, estados, decisiones y dependencias del documento. Sin compilación ni pruebas nuevas del producto. Todo comando siguiente está propuesto. Los totales previos nunca certifican un cambio posterior.

### Preparación y claves de la tabla de lotes

Usar PowerShell desde la raíz y un proceso de revisión aislado, sin conexiones heredadas, usuarios reales, envío de telemetría ni salida de red externa. Fijar correo, IA, mapas, catálogo, cambio, tiendas y notificaciones a dobles locales según el caso. No iniciar los hosts normales con la configuración del usuario. Mantener desactivada la aceptación automática de snapshots, sin exportaciones privadas. Usar paquetes ya presentes. Si falta un paquete, informar el bloqueo sin instalarlo. Comprobar el código de salida de cada comando antes de continuar.

**G** aplica al principio y al final de todos los lotes. Registrar también archivos nuevos y la diferencia frente al estado inicial. Si una herramienta resumida oculta un error, revisar la salida original. En L-01 añadir la comprobación específica de exclusiones de su ficha.

```powershell
rtk git status --short
rtk git diff --stat
git rev-parse HEAD
git status --short -uall
git diff --cached --stat
git diff --check
git diff --cached --check
dotnet --list-sdks
dotnet workload list
```

En las fichas, **P** requiere un clúster PostgreSQL de prueba exclusivo, inicializado en directorio temporal nuevo con SCRAM, UTF-8 y puerto libre en loopback. Nunca reutilizar la conexión de aplicación ni una instancia del equipo. Usar credenciales efímeras solo en el proceso de pruebas, sin imprimirlas. El rol de ese clúster necesita poder crear la base adicional de catálogo. Configurar `TRAVELCOMPANION_TEST_POSTGRES` únicamente para ese clúster verificado. Usar la misma precaución para la suite completa A, incluso en lotes sin P. Si no está disponible, marcar los casos relacionales bloqueados y distinguirlos de los casos unitarios. Detener solo la instancia creada con `pg_ctl -D $directorioTemporal -m fast -w stop` en la limpieza. No ejecutar migraciones sobre otra base.

**A, M, S, W y T** designan las suites API, lógica de Mobile y Shared, la compilación del worker y el banco de planificación. Ejemplo de base común en Windows. Elegir un directorio de salida distinto por instantánea y plataforma. En otro host ajustar la ruta del almacén local.

```powershell
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = '1'
$out = Join-Path $PWD ('artifacts/plan-' + [guid]::NewGuid().ToString('N'))
$local = @("-p:RestoreSources=$HOME/.nuget/packages", "-p:NuGetAudit=false")
$build = @("--artifacts-path", $out, "--verbosity", "minimal", "-c", "Release", "-p:RunAnalyzers=true", "-p:EnableNETAnalyzers=true")
$test = @("--artifacts-path", $out, "--verbosity", "minimal", "-c", "Release", "--no-build", "--no-restore")
$A = 'tests/TravelCompanion.Api.Tests/TravelCompanion.Api.Tests.csproj'
$M = 'tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj'
$S = 'tests/TravelCompanion.Shared.Tests/TravelCompanion.Shared.Tests.csproj'
$W = 'src/TravelCompanion.Notifications.Worker/TravelCompanion.Notifications.Worker.csproj'
$T = 'tools/DayPlanPerformance/DayPlanPerformance.csproj'
$mobile = 'src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj'
$shared = 'src/TravelCompanion.Shared/TravelCompanion.Shared.csproj'
```

Para A, M o S usar primero la clase o método de la ficha y luego la suite afectada. El ejemplo corresponde a L-05. Para las demás cambiar `$proyecto` y `$filtro` por el proyecto y la clase existentes o la nueva regresión que se acaba de añadir. Exigir casos descubiertos y ejecutados. Para cambios compartidos repetir A, M y S y compilar los consumidores reales.

```powershell
$proyecto = $A
$filtro = 'FullyQualifiedName~CommercePlanningTests'
dotnet build $proyecto @build @local
dotnet test $proyecto @test --filter $filtro
dotnet test $proyecto @test
```

**C** reproduce el trabajo relacional de `azure-pipelines.yml:152-163`. Requiere A compilado y P activo. Comparar la lista con el TRX, comprobar que el método renombrado tiene resultado Passed y que no se redujo la cobertura de los demás. Evitar confundir un caso omitido con una ejecución satisfactoria.

```powershell
dotnet test $A @test --list-tests --filter "FullyQualifiedName~Postgres"
dotnet test $A @test --filter "FullyQualifiedName~Postgres" --results-directory $out --logger "trx;LogFileName=postgres-tests.trx"
```

**W** carece de proyecto propio de tests. Para L-03 y L-09 probar el código real con emisor falso en TA. Preferir enlazar los archivos mínimos del worker en TA como hace Mobile.Tests si no hay conflictos. Si se necesita el ensamblado completo, comprobar una referencia solo desde tests sin duplicar la entrada Program ni crear ciclos. Nunca hacer que la API referencie al worker. Compilar W y ejecutar A con los casos nuevos. **T** requiere P para la ejecución. El primer argumento del banco es la ruta de salida. Usar su DLL de Release recién compilada y verificar que se encontró exactamente una.

```powershell
dotnet build $W @build @local
dotnet build $T @build @local
$banco = @(Get-ChildItem (Join-Path $out 'bin/DayPlanPerformance') -Filter DayPlanPerformance.dll -File -Recurse)
if ($banco.Count -ne 1) { throw 'Revisar el artefacto del banco' }
dotnet $banco[0].FullName (Join-Path $out 'day-plan-performance.json')
```

**N** abarca compilación de la app y revisión nativa. Compilar Android en todo cambio que afecte al cliente o a Shared. Repetir con `net10.0-windows10.0.19041.0` si procede y `net10.0-maccatalyst` en Mac para medios o código Apple. No propagar `TargetFrameworks` a Shared. El ejemplo usa un endpoint local inerte para build. En ensayos funcionales usar la configuración de revisión ya admitida y una API de pruebas aislada accesible desde el dispositivo.

```powershell
$tfm = 'net10.0-android'
$destino = Join-Path $out $tfm
dotnet restore $mobile --artifacts-path $destino --verbosity minimal "-p:TargetFramework=$tfm" @local
dotnet restore $shared --artifacts-path $destino --verbosity minimal @local
dotnet build $mobile --artifacts-path $destino -c Release -f $tfm --verbosity minimal --no-restore -p:RunAnalyzers=true -p:EnableNETAnalyzers=true -p:TravelCompanionApiBaseUrl=https://127.0.0.1:1 @local
dotnet msbuild $mobile -p:Configuration=Release "-p:TargetFramework=$tfm" -getProperty:PublishTrimmed,TrimMode,RunAOTCompilation,PublishAot,AndroidLinkMode,AndroidEnableProfiledAot,MauiEnableXamlCBindingWithSourceCompilation
```

En Mac con packs disponibles, reproducir además la variante iOS de `azure-pipelines.yml:217-220` si el host admite simulador x64. Ajustar RID y arquitectura conjuntamente al simulador instalado si difiere, y registrar la diferencia. No firmar para distribución.

```powershell
$destino = Join-Path $out 'net10.0-ios'
$ios = @('-p:RuntimeIdentifier=iossimulator-x64','-p:PlatformTarget=x64')
dotnet restore $mobile --artifacts-path $destino --verbosity minimal -p:TargetFramework=net10.0-ios @ios @local
dotnet restore $shared --artifacts-path $destino --verbosity minimal @local
dotnet build $mobile --artifacts-path $destino -c Release -f net10.0-ios --no-restore --verbosity minimal @ios -p:CodesignKey= -p:CodesignProvision= -p:CodesignRequireProvisioningProfile=false -p:TravelCompanionApiBaseUrl=https://127.0.0.1:1 @local
```

### Cobertura de regresión pendiente

Cada fila V identifica una comprobación transversal de la matriz de AUDITORIA.md (líneas 339–385, 408–452 y 530). No autoriza cambios adicionales. Aplicarla a los recorridos afectados por el lote. Las filas sin lote activo conservan el hueco de cobertura para el siguiente trabajo relacionado.

| Control | Recorrido y lotes relacionados | Prueba pendiente y evidencia necesaria |
|---|---|---|
| V-01 | Login, App, Shell, Cuenta y sincronización. L-05, L-07, L-12, L-22, L-26, L-28, L-30 y L-47 | Simular login anterior sin capacidad Free persistente, activación con y sin red, solicitud descartada mientras el coordinador trabaja, nuevo disparo, suspensión, reanudación, destrucción y reingreso de otra cuenta. Comprobar sesión en memoria, SecureStorage, token revocado en servidor, navegación, transferencias y eventos solo del contexto vigente. |
| V-02 | Permisos, viajes y contenido. L-06, L-18, L-24, L-25, L-29 y L-30 | Cruzar anónimo, sesión vencida, Free temporal y persistente con y sin viaje, prueba vencida, Builder, BuilderReadOnly, curado, administrador y varios viajes propios, archivado y ajeno. Contrastar UI, HTTP y filas. Diferenciar lectura permitida de escritura en el viaje activo. Nunca dejar que una caché prevalezca sobre revocación o expiración conocida. |
| V-03 | Cuenta, asistente, día, gastos y diario. L-05, L-06, L-23, L-28, L-31, L-41 y L-47 | Con doble de transporte cortar antes del envío y justo después del commit. Repetir tras doble toque, cancelación, pérdida de red, vuelta al primer plano y reinicio. Contrastar clave, señal, filas y revisión en otra conexión. En gastos la misma mutación pendiente debe recuperar un único efecto. Si hubo otra escritura, esperar conflicto y preservar edición local. En diario enfrentar borrado remoto y borrador sin resucitar la entrada. |
| V-04 | Rutas y clientes anteriores. L-06, L-10 a L-12, L-31 y L-38 | Probar JSON antiguo sin opcionales y lectores que ignoran campos nuevos, ambos alias de guardado y las rutas retiradas con 410. Mantener el ID de la tarjeta al reintentar en memoria. Comprobar cabecera y cuerpo, Retry-After y cancelación bajo el límite del cliente. Salir de la pantalla no cancela necesariamente el POST. Separar reproducción con fixtures de ejecución real de una versión anterior. |
| V-05 | MAUI, XAML, navegación, mapas y asistentes. L-07, L-10 a L-13, L-15, L-26, L-34 y L-49 | En Android e iOS Release revisar arranque frío y caliente, carga, vacío, error, reintento, teclado, texto ampliado dentro de la app, textos largos, ES/EN, permiso de ubicación denegado, iconos, superposición de pines y regreso a la pestaña. Verificar controles de 48 dp, descripción localizada y estilo editorial existente. Preservar el ajuste de bindings con Source en `Directory.Build.props:2-5`. Verificar traducción, recorte, Paywall y navegación antes de cambiar compatibilidad. |
| V-06 | Caché, gastos, archivos, calendario y diario. L-27, L-35, L-37 y L-42 a L-44 | Recuperación de copia cifrada sin clave, permiso de fotos denegado, documento ilegible, vínculo externo, exportación PDF y CSV, borrador con foto, álbum, cambio de idioma, viaje y cuenta. Probar lectura tras reinicio y cancelación. Comparar huella de originales sin abrir datos reales. |
| V-07 | API, Razor, importador y administración. L-02 a L-05, L-08, L-17, L-20, L-21 y L-36 | Con host local verificar HTTPS y cabeceras reenviadas, cookie Secure y HttpOnly, antifalsificación, rol y logout. Probar importador con libro sintético, firma válida o inválida, tamaño, tiempo y versión con dobles. No publicar ni abrir exportaciones, históricos o artefactos privados. La cobertura de otras vistas y estilos sigue parcial. |
| V-08 | Catálogo, recomendaciones, rutas, ranking e IA. L-10, L-11, L-14, L-18, L-19, L-25, L-40 y L-46 | Evaluar caída independiente del origen externo, 503 y Retry-After, recuperación y retirada de lugar. Distinguir salud de la base principal de disponibilidad del catálogo. Preservar límites, minimización de mensajes, consentimiento y diagnóstico sin cuerpos. Validar conectividad solo contra dobles. Quedan combinaciones editoriales y de preferencias sin agotar. |
| V-09 | Worker, push, alarmas y enlaces. L-03, L-09 y L-39 | Emisor simulado, dos réplicas, dispositivo revocado, hora vencida, reinicio y permiso denegado. Antes de push real verificar registro, recepción, apertura en frío, usuario equivocado y sesión expirada. La URI generada por el worker no acredita integración del esquema. Los intents locales de Android son un recorrido distinto. |
| V-10 | Compras, bajas, conciliación y tareas alojadas. L-32 a L-34 y L-36 | Con dobles de Google y Apple, verificar firma, entorno, reentrega, interrupción entre efectos, retención y revocación sin restaurar propiedad errónea. Distinguir evidencia del puente Apple, servidor y tienda real. Excluir ventas, cuentas, recibos reales y purgas. |
| V-11 | Datos, plataforma y operaciones. L-01, L-04, L-16, L-20 y lotes P | Ejecutar migraciones existentes solo sobre base desechable y contrastar índices y concurrencia. No se cubrieron exhaustivamente migraciones históricas, semillas, EF generado, paquetes transitivos, cortafuegos efectivos, telemetría o ramas remotas. Mantener separados Docker, Render, Terraform, Azure, GitHub y scripts de despliegue. Ningún plan o aplicación de infraestructura. |
| V-12 | Utilidades e inventario restante. L-16 y mediciones pendientes | DevBootstrap, CatalogAdmin y DayPlanReview/Seed solo se compilaron. Preparar QueryPerformance únicamente en una tarea que autorice generar sus fuentes. Quedan en inventario recursos gráficos restantes, documentación, prompts, plantillas, archivos comprimidos, metadatos de herramientas y DTO sin consumidores críticos. No ejecutar archivos ajenos ni confundir una comprobación de sintaxis con una prueba de integración. |

**Restricciones de revisión nativa.** Acceder a la app de revisión por PIN o contraseña. Si se bloquea el sistema, el usuario lo desbloquea manualmente. Sin biometría ni TalkBack. Dejar explícita la cobertura de lector de pantalla sin ejecutar. No cambiar escala, densidad, modo oscuro, rotación ni otros ajustes del sistema. Simular red, localización, reloj y tamaño de texto dentro del entorno de prueba. Si no hay hardware, registrar la limitación separada del resultado de implementación y de las pruebas lógicas.

**Mediciones.** En cada lote fijar escenario, hardware, runtime, versión, compilación Release, datos sintéticos, número de repeticiones y condición fría o caliente. Repetir antes y después con idéntica carga. Para N y 2N declarar N y la distribución de datos. Registrar muestras, p50 y p95 si hay suficientes repeticiones, contadores HTTP/SQL, asignaciones o pico de memoria según la ficha. Para carreras usar barreras deterministas y conexiones separadas. Para permisos, comparar conjuntos de IDs sintéticos y estados observables. Si la mejora está dentro de la variabilidad o altera orden, acceso o integridad, descartar la optimización. No fijar un ahorro supuesto.

## Registro de ejecución y cierre

Antes del primer cambio de cada lote, desglosar en una lista bajo control de versiones cada resultado independiente de la columna de aceptación y de las pruebas de la ficha. Conservar el ID raíz y sufijos estables. Por ejemplo, `CTA-01.a` cubre correo nuevo recuperable, `CTA-01.b` consentimiento persistido al aceptar y `CTA-01.c` retirada persistida con ingesta rechazada. Cada variante crítica y comprobación V aplicable debe quedar ligada al símbolo de producción. Evitar certificar todo un flujo por la existencia de un helper. El plan de claridad diaria y su script de cierre corresponden a otra iniciativa.

| Campo por criterio | Registro inicial para todos los lotes |
|---|---|
| Implementación | Pendiente. Registrar archivos, recorrido real y cambio mínimo. |
| Automatización | Pendiente. Añadir caso, comando, resultado, muestras y omitidos con causa. |
| Nativo | Pendiente si afecta a la app. Anotar plataforma, equipo, idioma, build y resultado o impedimento. Justificar cuando no corresponda. |
| Trazabilidad | Registrar HEAD, huella de fuentes y SHA-256 del artefacto evaluado, con `Get-FileHash -Algorithm SHA256`. Un cambio posterior obliga a repetir las comprobaciones afectadas. |
| Cierre | Comparar otra vez flujo, aceptación y exclusiones. Verificar diff preparado, sin preparar y nuevos archivos. Conservar datos ya confirmados y cambios ajenos al revertir. No dar por ejecutado lo que quede bloqueado. |

**Control de consistencia de esta edición.** Los 42 IDs tienen destino único, además de las 9 acciones desglosadas. Las propuestas 0 a 13 de la auditoría están representadas. Cada lote tiene un único ID principal. Todas las dependencias apuntan a números anteriores y las de L-01 a L-19 están dentro de esa misma secuencia. Hay 13 decisiones pendientes con opciones y consecuencia. No se ha aplicado ninguna. Esta primera edición conserva la auditoría original y deja todo el trabajo de implementación para el Goal 3.
