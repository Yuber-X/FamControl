# TODO.md — FAControl

> Actualizado: 2026-12-12 (asistente del cliente — Fase 1 hecha)

## Asistente del cliente (bot local, sin IA) — en progreso

Guía a las usuarias con poca práctica: dice los pasos, lleva a la pantalla
correcta de un toque, responde dudas típicas. El bot nunca borra solo; lleva
al flujo seguro y la persona confirma. Decisiones tomadas con Yuber el
2026-12-12: (1) guía + pre-llena + confirma la persona; (2) personaje
*placeholder* ahora, pixel-art después.

- [x] **Fase 1 — cimientos.** Motor (`AsistenteService` + `CoincididorTemas`),
      guión JSON embebido, panel desplegable en el shell, navegación «a un
      click», guión semilla de PrestControl (10 temas, incl. eliminar
      préstamo). 13 pruebas, 606 en verde en total. Compila sin warnings.
- [x] **Fase 2 — el personaje.** `PersonajeControl` con cinco poses animadas
      (quieto, hablando, señalando, error, celebrando) vía `VisualStateManager`.
      Placeholder (emoji) ahora; el pixel-art se intercambia dentro del control.
- [x] **Fase 3 — «muéstrame cómo».** Modo guiado paso a paso dentro del panel
      (una instrucción a la vez, Anterior/Siguiente, progreso, celebración al
      final). *Nota:* el resaltado del botón real EN la pantalla quedó como
      mejora futura (toca muchas Views; el paso a paso en el panel ya cubre el
      caso de la clienta que se pierde).
- [x] **Fase 4 — acciones a un click.** El bot navega a la pantalla correcta
      (Préstamos, Cobros, Reciclaje, Configuración…); la operación final siempre
      la confirma la persona en el flujo seguro. El pre-llenado fino de cada
      formulario queda para cuando se pida (hoy navega + guía).
- [x] **Fase 5 — documentar errores.** `IncidenteService` → `incidentes.jsonl`,
      botón «Reportar un problema» + envío por WhatsApp, y la red de seguridad
      global deja constancia de errores no controlados.
- [x] **Fase 6 — contenido completo.** Temas de DealControl y POS-500, filtrados
      por modo. 14 pruebas del asistente, 607 en verde en total.
- [ ] **Fase 7 — actualizador e instalador.** *Pendiente a propósito:* se hace
      DESPUÉS de tu revisión visual, para no empaquetar UI sin smoke test.

### Abierto para Yuber (no bloquea)

- [ ] Revisar visualmente el panel y la voz de las respuestas (tu paso de test).
- [ ] ¿Nombre propio para el asistente? (hoy dice «Asistente» a secas.)

## Reporte al buró de crédito / Equifax (2.8.0)

- [x] Migración 051: 16 campos del buró en `cliente`, y `tipo_buro` +
      `reestructurado` en `prestamo`. Todos opcionales
- [x] Relleno automático de sexo, nacionalidad, estado civil y ocupación desde
      el pagaré notarial, donde la ficha estaba vacía
- [x] Sección plegada "Datos para el buró de crédito" en la ficha del cliente
- [x] `CalculadorBuro`: estatus N/S/A/L/C, los diez tramos de atraso, monto
      adeudado, total en atraso y cuota pactada. 42 pruebas
- [x] `ExportadorBuro`: escribe sobre la plantilla real de Equifax y verifica
      los 50 títulos antes de tocar una celda. 10 pruebas
- [x] Pantalla en Reportes › "Buró de crédito": revisión previa, qué falta por
      cliente, y clasificación de préstamos desde la misma grilla

### Hay que preguntarle al cliente ANTES de mandar el primer archivo

- [ ] **Un préstamo cancelado, ¿cómo se reporta?** Hoy sale "C" (castigado) si
      quedó capital sin recuperar, y "S" si no quedó nada. Es una decisión de
      negocio y le marca el historial al deudor: confirmarlo con Verónica y,
      si se puede, con el propio buró
- [ ] **El código de afiliado.** La plantilla trae "NOMBRE DEL AFILIADO.." y
      "AF0000....." como texto de ejemplo en las filas 1 y 2. Equifax le asignó
      uno a la financiera: hay que ponerlo antes del primer envío
- [ ] **¿Cada cuánto se reporta?** Mensual, quincenal. De eso depende si
      conviene dejarlo programado como el export automático
- [ ] **¿Los préstamos de AutoControl van como FIV?** Hoy entran al reporte y
      se clasifican a mano; si siempre son financiamiento de vehículo,
      conviene proponerlo solo

### Pendiente de probar a mano

- [ ] Abrir Reportes › Buró de crédito, preparar y revisar que los estatus
      coincidan con lo que muestra Cobros
- [ ] Clasificar dos o tres préstamos en la grilla, guardar, y volver a
      preparar: los faltantes tienen que bajar
- [ ] Generar el archivo y abrirlo en Excel al lado de la plantilla original
- [ ] Editar un cliente, llenar la sección del buró, guardar y reabrir

### Lo que quedó afuera a propósito

- [ ] **Clasificar el préstamo desde el formulario de "Nuevo préstamo".** Hoy
      solo se hace desde la grilla del reporte, así que todo préstamo nuevo
      nace sin tipo y el reporte lo marca como faltante. Funciona, pero
      conviene que se cargue de entrada
- [ ] **Codeudores.** La columna RELACIÓN TIPO siempre va en 1 (deudor) porque
      FAControl no los modela. Si la financiera empieza a tomarlos, hay que
      agregarlos y reportarlos con 2

## El recibo muestra solo el capital (2.7.3)

- [x] "Saldo restante" del recibo = capital pendiente, sin los intereses por venir
- [x] La etiqueta ahora dice "Saldo restante (capital)"
- [ ] Probar a mano: cobrar una cuota y comparar el recibo con el capital del préstamo

## Cantidad de cuotas oculta en el préstamo abierto (2.7.2)

- [x] El campo desaparece (Collapsed: tampoco se llega con Tab) y vuelve al
      cambiar de método. Prueba de pantalla nueva
- [ ] Probar a mano: elegir el préstamo abierto, volver a Sistema francés

## El préstamo abierto: 36/48 meses y fecha límite (2.7.1)

- [x] Selector de meses 36 o 48 (antes 12 fijos)
- [x] Interruptor "Tiene fecha límite" (apagado por defecto), guardado en la base (050)
- [x] Con fecha límite: renglón FECHA LÍMITE en el pagaré y la fecha en el acta
- [x] Sin fecha límite: el papel dice que el capital se salda cuando el deudor abone
- [x] Un plazo que no sea 36 ni 48 (importación vieja) cae al más corto

### Pendiente de probar a mano
- [ ] Crear uno con 48 meses y el interruptor encendido: el pagaré muestra la fecha
      límite y el acta dice "a más tardar el ..."
- [ ] El mismo con el interruptor apagado: no aparece la fecha en ningún papel

## El préstamo abierto sin cuotas (2.7.0)

- [x] El método guardado como 'frances_abierto' pasa a ser interés mensual +
      capital al final; el abono baja capital, interés y el capital del final
- [x] Cantidad de cuotas deshabilitada; el sistema proyecta 12 meses
- [x] Pagaré sin cuadro de cuotas: total a pagar + fecha del préstamo
- [x] Cobros: solo la cuota que se está cobrando
- [x] Detalle: solo los pagos hechos
- [x] Campo y columna "fecha del préstamo" (049), que Importar préstamos ya leía
- [x] Acta notarial redactada para este método

### Para confirmar con el cliente
- [ ] La fecha límite del préstamo abierto ("iremos avanzando", 2026-09-17).
      Hoy se proyectan 12 meses solo para tener vencimientos y un total
- [ ] El nombre nuevo del método en la lista ("Préstamo abierto (interés
      mensual, abonos a capital)")

### Pendiente de probar a mano
- [ ] Crear uno abierto: la cantidad de cuotas no deja escribir y el pagaré sale
      con el total y la fecha
- [ ] Cobrar el mes y abonar: el interés del mes siguiente baja y el capital del
      final también
- [ ] Un préstamo abierto creado ANTES de la 2.7.0 (si existe): su tabla vieja
      queda, pero el detalle ahora muestra solo lo pagado

## Importar préstamos: Cancelar y duplicados (2.6.1)

- [x] Botón Cancelar: limpia todo (pregunta; lo registrado queda)
- [x] Aviso de préstamo idéntico al registrar: sobrescribir (sin cobros) o cancelar
- [x] Decisión de Yuber (2026-09-14): con cobros NO se sobrescribe

### Pendiente de probar a mano
- [ ] Importar dos veces el mismo papel: el aviso sale, Sí manda el viejo a Reciclaje
- [ ] Mismo caso con un cobro en el viejo: solo deja cancelar
- [ ] Usuario sin permiso de eliminar préstamos: explica y cancela

## Correcciones de la prueba de Importar préstamos (2.6.0)

- [x] Texto oscuro ilegible en modo oscuro
- [x] Documento con solo los datos del cliente: llena el cliente y deja el préstamo libre
- [x] Completar con otro archivo (completar el cliente / agregar clientes / empezar
      de nuevo) con opción de reemplazar o no lo ya escrito; cada campo recuerda si
      salió de una foto
- [x] Imprimir contratos: registra primero y abre vista previa con los 3 contratos
      y casillas; se quitó "Imprimir todos"
- [x] Fotos: Tesseract (modelo spa best) como lector principal + OCR de Windows como
      segunda opinión; la tabla del millón ahora lee el capital
- [x] Instalador y actualizador instalan el runtime de VC++ x64 si falta
- [x] Registro que falla a mitad: marca lo que ya entró (no se duplica al reintentar)

### Pendiente de probar a mano
- [ ] En la PC del cliente: foto de la tabla del millón → capital 1,000,000.00 con
      el aviso "solo lo encontró uno de los dos lectores"
- [ ] Tabla de amortización (foto) + ficha del cliente (Word) con "Completar"
- [ ] Imprimir contratos con dos préstamos y dos contratos marcados: 4 hojas y 4
      copias en el expediente
- [ ] Actualizar desde la 2.5.0 en una PC sin VC++ runtime (la instalación silenciosa)

## Importar préstamos (2.5.0)

- [x] Lectores: fichas de clientes, pagaré notarial, pagaré, tabla de amortización
- [x] Extractor: PDF (PdfPig, con OCR de las páginas escaneadas), Word, Excel, foto
- [x] Plantilla de Excel (crear y leer exacto)
- [x] Validador: avisos amarillo/gris, cruce de números, OCR siempre se confirma
- [x] Pantalla con dos contadores, scroll por sección, cliente manual cuando el
      documento trae solo el préstamo, cliente existente por cédula
- [x] Imprimir contratos (borrador o real) e imprimir todos
- [x] Probado con los archivos reales de Active\FamControl\Old (fuera del repo):
      los 10 préstamos de la cartera, el pagaré, el acta y las fotos

### Limitaciones que hay que decirle al cliente
- [x] Una FOTO de una pantalla chica sale ilegible para números (la tabla del
      millón: el capital salió "RD$I"). Resuelto en la 2.6.0 con Tesseract.
      Capturas de pantalla y PDF igual se leen mejor
- [ ] Los pagos anotados en los papeles NO se registran: van a las notas del
      préstamo y se cargan en Cobros
- [ ] Windows necesita el reconocimiento de texto en español instalado para las
      fotos; si falta, la pantalla explica cómo agregarlo

### Pendiente de probar a mano
- [ ] Importar la cartera en PDF, registrar un cliente con autorización de admin
      desde un usuario cobrador, y ver el préstamo en Préstamos con su nota
- [ ] Descargar la plantilla, llenarla en Excel con dos préstamos del mismo
      cliente e importarla
- [ ] Una foto con el celular de una ficha en papel

## Ronda del 2026-09-14 — detalle, cobros, permisos y actualizador (2.4.0)

- [x] Launcher: version en insignia dorada arriba a la derecha (la del pie
      existia desde la 2.1.1 y nadie la veia)
- [x] Cobros: boton "Ir al prestamo"
- [x] Detalle: Abonado = capital_pagado
- [x] BUG: semaforo ignoraba el estado guardado; cuotas pagadas por abono o
      liquidacion salian morosas
- [x] BUG: saldo del detalle, de la lista de prestamos y del reporte por
      cliente contaban el interes exonerado
- [x] Permisos que "no aparecen": verificado que la 2.3.0 los muestra; la PC
      del cliente tiene una version < 2.2.1
- [x] Aviso al abrir si la PC esta desactualizada respecto de la base
- [x] Instalador/actualizador cierran FAControl solos (probado: por las
      buenas en 2 s; proceso terco forzado a los 10 s)
- [x] Voseo en MANUAL.md (el barrido anterior no agarraba "Hacé", "cerrá") e
      INSTALL.md completo

### Para confirmar con el cliente
- [ ] En que version estaba la PC de Marleni (ahora se ve arriba a la
      derecha del launcher). Actualizar TODAS las PCs de la red con la 2.4.0

### Pendiente de probar a mano
- [ ] Cobros > elegir un prestamo > "Ir al prestamo" abre su detalle
- [ ] Prestamo con cuota pagada por abono: sale "Pagada" y el saldo baja
- [ ] Actualizar con FAControl ABIERTO: el actualizador avisa, lo cierra y
      queda en 2.4.0

### Siguiente: Importar prestamos (para la proxima actualizacion)
- [ ] Pedido completo en el txt del 2026-09-14. Pendiente de definir con
      Yuber: librerias para leer PDF/DOCX/Excel

## Ronda del 2026-09-13 — metodos abiertos y pagare notarial (2.3.0)

Pedidos del txt de `Freelancer - Claude Active\FamControl` (2026-09-12) y del
chat con Marleni y Jean Carlo (2026-09-11).

- [x] Pagare notarial: nombres cortados al imprimir. Causa: tres paginaciones
      distintas + tabla de firmas partible. `DocumentoImprimible` + `BloqueFirmas`
- [x] Notarial: firmas en la segunda hoja, "FIN DEL ACTO", pie de pagina
- [x] Pagare: mismos margenes en vista previa, PDF e impresora
- [x] Metodo nuevo: interes fijo primero, capital despues (abierto a abonos)
- [x] Metodo nuevo: sistema frances abierto
- [x] Migracion 048 (ENUM) con prueba sobre base vieja
- [x] Barrido: el acta decia "cuotas de X cada una" en metodos de cuotas variables
- [x] Barrido: el paginador ya no revienta si se pide la misma hoja dos veces
- [x] Manual: metodos abiertos, abono a capital en Cobros, como sale el notarial;
      voseo que quedaba

### Decisiones de Yuber (2026-09-13)
- Diferido abierto: tras un abono, MISMO PLAZO y cuota baja
- Frances abierto: tras un abono, MISMA CUOTA y plazo mas corto
- El interes pagado NO rebaja capital; solo los abonos

### Para confirmar con el cliente
- [ ] El texto nuevo del acta (cuotas de monto variable, clausula de abonos y
      FIN DEL ACTO) conviene que lo lea su notario antes de usarlo
- [ ] "Trata de alargarlo un poco mas" se interpreto como alargar el cierre
      (constancia de fin); si querian mas clausulas, hay que pedirselas

### Pendiente de probar a mano
- [ ] Imprimir en papel el notarial de un prestamo real: firmas juntas en la
      hoja 2, nombres completos, pie con numero de pagina
- [ ] Crear un prestamo "frances abierto", cobrar la primera cuota con abono y
      ver en el detalle las cuotas canceladas en cero al final
- [ ] Crear un "interes primero, capital despues (abierto)" y en Cobros escribir
      un abono: leer el aviso de como queda la proxima cuota antes de registrar

## Ronda del 2026-09-10 (tarde) — permisos y fantasmas (2.2.1)

- [x] BUG: los permisos de la 2.2.0 no salian en Usuarios > Permisos. El
      catalogo se arma con lo que otorgan los roles DE LA ESTANCIA, y se les
      habia dado solo a Admin/Programador (roles globales). Tabla nueva
      `permiso_modo`: declara a que catalogo pertenece un permiso SIN que
      ningun rol lo otorgue
- [x] Tres permisos y no uno: `reciclaje`, `reciclaje_restaurar`,
      `reciclaje_eliminar`. Cada boton mira el suyo
- [x] Prueba de integracion `ReciclajeRecalculoTests`: foto de 16 numeros antes
      y despues de eliminar y de restaurar
- [x] La prueba se valido ROMPIENDO un filtro a proposito: cayo nombrando los
      RD$ 17,600 fantasma. No pasa en vacio
- [x] Auditoria de los 5 repositorios: ninguna consulta suma cuota/pago sin
      pasar por prestamo
- [x] `Permisos.Todos` completado (solo lo usan las pruebas)

### Pendiente de probar a mano
- [ ] Entrar a Usuarios > Permisos y ver los CUATRO checkboxes nuevos:
      Prestamos (eliminar), Reciclaje, Reciclaje (restaurar) y
      Reciclaje (borrar para siempre)
- [ ] Crear un usuario con `reciclaje` y `reciclaje_restaurar` pero SIN
      `reciclaje_eliminar`: tiene que ver la papelera y el boton Restaurar,
      y NO el boton Eliminar
- [ ] Con un prestamo real: mirar el Panel, eliminarlo, confirmar que los
      numeros bajan, restaurarlo y confirmar que vuelven

## Ronda del 2026-09-10 — eliminar prestamo y Reciclaje (2.2.0)

Pedidos del txt de `Freelancer - Claude Active\FamControl` y del chat.

- [x] Migracion 046: borrado logico en `prestamo`, tabla `ncf_liberado`,
      permisos `prestamos_eliminar` y `reciclaje` (con backfill a los Admin)
- [x] Prestamos > Editar: boton "Eliminar prestamo" con motivo obligatorio
- [x] Casilla para liberar el NCF; marcada sola SOLO si no hay cobros
- [x] La bolsa de liberados se sirve antes de avanzar `ncf_secuencia.proxima`
- [x] Panel, Reportes, Clientes y Exportacion filtran `deleted_at IS NULL`
      (28 puntos en 5 repositorios). Historial NO filtra, a proposito
- [x] Menu principal > Reciclaje: 3 gavetas, Ver detalle / Restaurar / Eliminar
- [x] 15 dias de gracia y purga automatica al abrir la estancia
- [x] Restaurar recupera el NCF si sigue sin usarse; si no, avisa
- [x] Anchos fijos y scroll horizontal en la rejilla (nunca `*`)
- [x] Voseo restante en `AlquilerService` (3 mensajes)
- [x] 8 pruebas del contador de 15 dias

### Para preguntarle a Yuber
- [ ] **Un prestamo de AutoControl eliminado deja el vehiculo en 'vendido'.**
      El financiamiento de un vehiculo es un `prestamo` con `vehiculo_id`, y al
      venderlo el vehiculo pasa a 'vendido'. Si ese prestamo se elimina, la
      consulta del prestamo activo ya lo filtra (queda "sin prestamo") pero el
      vehiculo SIGUE marcado como vendido. No lo devolvi a disponible por mi
      cuenta: el carro pudo haberse entregado igual, y eso lo sabe el negocio,
      no el sistema. El pedido del cliente hablaba de prestamos personales.

### Pendiente de probar a mano
- [ ] Crear un prestamo de prueba con NCF, eliminarlo LIBERANDO el comprobante,
      y confirmar que la proxima venta toma ESE numero y no el siguiente
- [ ] Eliminar un prestamo CON cobros: la casilla del NCF tiene que venir
      DESMARCADA y el aviso debe explicar por que
- [ ] Panel y Reportes: los totales tienen que bajar como si el prestamo
      nunca hubiera existido
- [ ] Historial: el prestamo eliminado tiene que seguir apareciendo, con el
      NCF liberado NOMBRADO en la descripcion
- [ ] Reciclaje: las tres gavetas cargan y ninguna columna se corta
- [ ] Restaurar un prestamo cuyo NCF ya se reuso: debe restaurar SIN
      comprobante y avisarlo
- [ ] Un usuario con `reciclaje` pero sin `prestamos_eliminar`: ve la pantalla,
      no ve Restaurar ni Eliminar
- [ ] Borrado permanente de un cliente que todavia tiene prestamos: se niega
      con un mensaje entendible

## Bug de la actualizacion 2.1.0 -> 2.1.1 (2026-09-05)

Reporte de Veronica: instalo la actualizacion y "esta todo igual que antes".

- [x] Causa: la app estaba abierta, sus DLL bloqueados, y Windows difirio los
      archivos al proximo reinicio. El asistente igual decia "termino"
- [x] El actualizador ahora VERIFICA la version del exe instalado al terminar y
      avisa con todas las letras si no coincide
- [x] Mutex de instancia + AppMutex en los dos .iss (protege de la proxima en
      adelante: la version instalada hoy todavia no lo tiene)
- [x] La version se ve en la pantalla de inicio, no solo en Ayuda
- [x] Mensajes del asistente: piden cerrar FAControl ANTES de continuar
- [x] 2.1.1 publicada y entregada

### Pendiente de probar a mano
- [ ] Con FAControl ABIERTO, correr el actualizador: tiene que avisar y no
      quedarse a medias en silencio
- [ ] Despues de actualizar, mirar abajo en la pantalla de inicio que diga
      "Version 2.1.1"

## Barrido de errores y publicacion 2.1.0 (2026-09-04)

- [x] Impresiones: el cierre de caja en Carta se recortaba en silencio
      (PrintVisual no pagina). Nuevo `VisualPaginado`; solo se activa en hoja
      suelta, en 80mm el rollo es continuo
- [x] Calculos: auditoria de invariantes del REPARTO de pagos
      (`AuditoriaRepartoDePagosTests`) — 4 metodos x 5 tasas x 5 plazos x 4
      montos, con los bordes de cada cuota
- [x] BUG que encontro esa auditoria: el mensaje de "el abono excede el capital"
      mostraba el capital TOTAL en vez del que queda despues del cobro, y decia
      cosas que no se entienden ("333.33 excede 1,000.00")
- [x] El acta no apocopaba: "uno (01) mes" -> "un (01) mes", "veintiuno (21)
      cuotas" -> "veintiuna (21) cuotas"
- [x] Pruebas del migrador para 044 y 045 (el camino que corre en la PC del
      cliente), incluyendo repetirlas sin romper nada
- [x] Verificado sin hallazgos: redondeo (30/30 con AwayFromZero, cero float en
      dinero), temporales (5/5 se borran en finally), simbolos de la interfaz
- [x] Version 2.1.0: publish self-contained + `FAControl_Setup_2.1.0.exe` (846 MB)
      y `FAControl_Update_2.1.0.exe` (61 MB)
- [x] 595 tests en verde (430 servicios + 165 datos)

### Pendiente de probar a mano
- [ ] Instalar `FAControl_Update_2.1.0.exe` sobre la instalacion del cliente y
      confirmar que arranca, migra la base sola y conserva licencia y ajustes
- [ ] Cerrar caja con 4 cajeros e imprimir en Carta: tienen que salir todas las
      hojas, no solo la primera
- [ ] Cerrar caja en 80mm: tiene que salir de corrido, sin cortes

## Ronda del 2026-09-04

Pedidos del txt de `Freelancer - Claude Active\FamControl`.

- [x] Botones de Nuevo Prestamo: 2 arriba compartiendo ancho, 1 abajo completo;
      los 3 del lateral reparten el ancho, texto mas grande y centrado
- [x] Todos los checkboxes clasicos a moderno (24). Estilo nuevo
      `Casilla.Moderna` para las 3 listas de permisos
- [x] Ventanas auto-ajustables: `VentanaAjustable` en las 24 + scroll y
      redimension en 7 formularios
- [x] BUG: el Launcher no abria maximizado (regresion del propio VentanaAjustable)
- [x] BUG: el boton de cerrar sesion salia como cuadrito vacio (U+23FB sin
      fuente declarada). Barrido de todo el XAML: no hay mas casos
- [x] "Guardar e imprimir" -> "Crear e imprimir"
- [x] Todos los campos del notarial en Nuevo Prestamo, precargados desde
      Configuracion, en rejilla de 3 columnas
- [x] Interruptor "Guardar estos datos en Configuracion"
- [x] Acta CONGELADA con el prestamo (migracion 045, tabla prestamo_acta)
- [x] Editar el acta desde Prestamos > Detalle > Editar, incluso con cobros
- [x] Voseo -> tuteo dominicano: 256 cambios en 2 pasadas
- [x] Lo de la factura de Jean Carlo: era un error real y ya estaba arreglado
      ("Pagado" vs "Abonado (parcial)"). El recibo de la foto es anterior

### Pendiente de probar a mano
- [ ] Abrir el Launcher y confirmar que sale maximizado
- [ ] Mirar la barra del perfil: los 3 iconos tienen que verse (ninguno cuadrado)
- [ ] Crear un prestamo con el acta llena, imprimir, despues CAMBIAR el notario
      en Configuracion y reimprimir: tiene que salir el notario viejo
- [ ] Corregir el notario desde Prestamos > Detalle > Editar y reimprimir
- [ ] Prender "Guardar estos datos en Configuracion", crear el prestamo y
      verificar que Configuracion quedo con los datos nuevos
- [ ] Revisar que ningun texto de la app quedo en voseo
- [ ] Abrir Editar prestamo y Contratos en una pantalla chica: deben entrar y
      poder scrollearse

### Falta de la lista
- [ ] Barrido general de errores (impresiones, archivos, calculos)
- [ ] Actualizador para el cliente + rehacer el instalador

## Ronda de los tres contratos (2026-09-03)

- [x] Pagare notarial armado desde la plantilla del cliente, con las fallas
      evidentes corregidas (dos clausulas "QUINTO", la frase cortada, erratas)
- [x] `NumeroALetras`: montos, porcentajes, plazos y fechas en letras
- [x] Concordancia de genero en toda el acta (sexo del deudor y de cada parte)
- [x] Tercer documento: el acta + la tabla de cuotas atras
- [x] Migracion 044: doce columnas del acta en `prestamo` + garantia a TEXT
- [x] Configuracion > Pagare notarial: notario, representante, 2 testigos,
      asiento social y condiciones por defecto
- [x] Nuevo Prestamo: seccion plegable con los datos del acta (todos opcionales)
- [x] Nuevo Prestamo: 3 tildes para elegir que se imprime (se recuerdan por PC)
- [x] Nuevo Prestamo: "Crear prestamo" solo guarda; "Guardar e imprimir" guarda
      e imprime lo tildado
- [x] Nuevo Prestamo: 3 botones sobre la vista previa lateral
- [x] Contratos (almacen): el boton "Pagare" pasa a "Contratos" y abre los tres
- [x] Prestamos > Detalle: boton "Contratos" + tarjeta con lo cargado del acta
- [x] ARREGLADO: el pagare nunca se archivaba (las dos pantallas no le pasaban
      el expediente a PagareWindow). Ahora los tres quedan archivados al imprimir
- [x] `PagareWindow` eliminada, reemplazada por `ContratosWindow`

### Pendiente de probar a mano
- [ ] Crear un prestamo con los tres tildados y contar que salgan tres papeles
- [ ] Verificar que los tres quedaron en Prestamos > Detalle > Archivos
- [ ] Crear un prestamo SIN datos del acta e imprimir el notarial: tiene que
      salir con rayas, no con basura ni con error
- [ ] Cargar el notario y los testigos en Configuracion y confirmar que el aviso
      de "falta..." desaparece
- [ ] Un acta con deudora mujer: revisar que diga dominicana, domiciliada,
      portadora y LA DEUDORA
- [ ] Una garantia larga (la del modelo del cliente) y ver que entre completa
- [ ] Un prestamo de 48 cuotas con el combinado: contar que la tabla llegue
      entera y no se corte
- [ ] Los 3 botones del lateral en Nuevo Prestamo, y que el mismo boton vuelva
      a la tabla de amortizacion

### Decision pendiente del cliente
- [ ] La mora del 20% se imprime en el acta pero el sistema NO la calcula:
      FAControl no tiene concepto de recargo por atraso. Si la van a cobrar de
      verdad es una funcionalidad aparte.

## Ronda del comprobante que se aprende solo (2026-09-03)

Pedido de Yuber sobre el NCF, en `Freelancer - Claude Active\FamControl`.

- [x] Marcador con el proximo comprobante en las 5 cajas de NCF (cobro de cuota,
      prestamo nuevo, cobro de alquiler, abono a plazo, "Asignar" del detalle)
- [x] Sin secuencia configurada NO se muestra marcador en ninguna caja
- [x] El switch nombra el numero ("Usar el comprobante B0200000046") y se
      deshabilita cuando no hay secuencia
- [x] El NCF digitado a mano queda de predeterminado y la secuencia continua
      desde el (los 5 caminos), y se reaplica cada vez que se cambia
- [x] Configuracion > NCF: la casilla limpia TODO al encenderse
- [x] Propiedad adjunta `Marcador.Texto` reusable en `Input.Texto`
- [x] 328 tests de servicios + los de datos en verde

### Pendiente de probar a mano
- [ ] Entrar a Cobros SIN secuencia configurada: la caja de NCF no debe mostrar
      marcador y el switch tiene que verse apagado y deshabilitado
- [ ] Configurar B02 proxima 45 y confirmar que las 5 cajas muestran B0200000045
- [ ] Digitar B0200000060 en un cobro, guardar, y verificar en Configuracion que
      la proxima quedo en 61
- [ ] Pegar un e-NCF de otra serie (E32...) y confirmar que la serie activa cambia
- [ ] Digitar un numero MAS VIEJO de la misma serie: la secuencia no debe retroceder
- [ ] Configuracion: apagar la casilla, guardar, volver a encenderla y confirmar
      que los campos quedan vacios
- [ ] Repetir en DealControl y confirmar que la secuencia de PrestControl no se movio

## Ronda del comprobante fiscal y las impresiones (2026-08-27)

Pedido del cliente en `Freelancer - Claude Active\FamControl\About the FamControl.txt`
y en los screenshots del 26 y 27 de agosto.

- [x] Comprobante fiscal por COBRO, no por prestamo (041). Era el reporte de
      Veronica: las 24 facturas de un prestamo salian con el mismo NCF porque
      `PagoService` copiaba `prestamo.Ncf` al recibo de cada cobro
- [x] NCF manual + switch en "Registrar pago" (PrestControl)
- [x] NCF manual + switch en cobro de alquiler y en abono a plazo (DealControl, 042)
- [x] `Switch.Moderno` en `Controles.xaml` — el "checkbox moderno" pedido
- [x] Columna NCF en las grillas de cobros del dealer (no imprimen recibo suelto)
- [x] `GuardarPdf` deriva el tamano del visual: la factura de venta y la ficha
      de vehiculo se guardaban en 80mm con contenido de hoja carta adentro
- [x] Titulo propio en cada PDF (todos decian "Recibo de pago")
- [x] La hoja del prestamo pasa a FlowDocument: con `PrintVisual` se recortaba
      la tabla de amortizacion, mismo defecto que el BLOCKER del pagare
- [x] 429 tests en verde (306 servicios + 123 base). Se reescribio
      `El_comprobante_sale_impreso_en_el_recibo_del_cobro`, que afirmaba el
      comportamiento VIEJO, y se agregaron 3 casos del reporte del cliente

- [x] Interes recalculado sobre capital rebajado en el prestamo abierto (043).
      Acotado a SoloInteres, solo con abono, y solo sobre cuotas NO vencidas
- [x] `cuota.capital_pagado`: el reparto interes/capital se GUARDA en vez de
      deducirse. La regla vieja "primero interes" se comia una cuota de interes
      de cada abono (820,000 en vez de 800,000), y el error se acumulaba
- [x] Recibo: "Pagado" si la cuota quedo saldada, "Abonado (parcial)" si no
- [x] Regresion propia corregida: `saldoAntes` se leia DESPUES del bucle que
      ahora actualiza las cuotas en memoria, y el recibo restaba el cobro dos
      veces. La cazo `FlujoPrestamoPagoTests`
- [x] 439 tests en verde (311 servicios + 128 base)

### Pendiente de probar a mano
- [ ] Prestamo abierto: abonar a capital y verificar que la cuota del mes que
      viene baja, y que las vencidas NO se mueven
- [ ] Dos abonos seguidos al mismo prestamo abierto: el segundo tiene que
      calcularse sobre el capital ya rebajado
- [ ] Cobrar una cuota completa y confirmar que el recibo dice "Pagado"
- [ ] Cobrar parcial y confirmar que dice "Abonado (parcial)"
- [ ] Cobrar dos cuotas del mismo prestamo con el switch prendido y verificar
      que salen DOS comprobantes distintos en los recibos
- [ ] Cobrar sin comprobante: el recibo no debe mostrar ninguno (antes mostraba
      el del prestamo)
- [ ] Pegar un e-NCF a mano y confirmar que la secuencia local NO se mueve
- [ ] Guardar una factura de venta y una ficha de vehiculo como PDF: tienen que
      salir en hoja carta, no en tira de 8cm
- [ ] Imprimir un prestamo de 24+ cuotas y contar que la tabla llegue completa
- [ ] Cobrar un alquiler y un plazo de venta con NCF, y ver la columna en la grilla

### Pendiente de hacer
- [ ] **Pagare notarial** (plantilla recibida el 2026-08-26). El cliente confirmo
      el 2026-08-27: "Vamos hacer ese solo" — el hipotecario y la oposicion de
      matricula quedan fuera por ahora. Necesita:
      - conversor numero -> letras en espanol (no existe en el proyecto)
      - nacionalidad / estado civil / ocupacion del cliente (no estan en el modelo)
      - notario, representante y 2 testigos configurables
      - las dos formas que pidio el cliente: automatico y editable
- [ ] Barrido general de errores en los 3 modos
- [ ] Version 2.1.0: actualizador + instalador recompilados

## Ronda de la prueba de Veronica (2026-08-20) — 2.0.2

- [x] Icono propio: monograma FA sobre navy, generado del logo vectorial
      (`scripts/marca/generar_icono.py`), 9 tamanos. Reemplaza la "P" morada
      heredada de la plantilla
- [x] Pagare al crear un prestamo: "no se puede establecer Owner en un Window
      que se ha cerrado". Las vistas se sueltan del ViewModel singleton al salir
      de pantalla, y ninguna ventana se cuelga de otra ya cerrada (`VentanaDuena`)
- [x] Corregir un prestamo diferido conservaba la cuota pactada: la ventana de
      correccion no mandaba `CuotaInicioCapital` y el servicio recalculaba con
      la sugerida, cambiandole la tabla al cliente
- [x] `docs/CORREO-GMAIL.md`: paso a paso del correo automatico, empezando por
      prender la verificacion en 2 pasos (sin eso Google esconde la pagina de
      contrasenas de aplicacion). La ayuda en Configuracion tambien
- [x] Barrido de invariantes de los calculos del POS-500
      (`AuditoriaCalculosPosTests`): totales, ITBIS, redondeo, cambio, comision,
      numero de factura y semaforo de caducidad. No encontro errores
- [x] `scripts/calidad/verificar_recursos_xaml.py` traido de MED-100: 90 claves
      usadas, todas definidas
- [x] Actualizador e instalador 2.0.2 recompilados
- [~] "¿Desde que cuota se cobra el capital?": se dio vuelta la pregunta y se
      REVIRTIO. Era confusion de uso, no un bug — el campo ya permite escribir
      la cuota. Si vuelve a aparecer el reporte, es tema de explicacion, no de
      codigo

### Pendiente de probar a mano
- [ ] Crear un prestamo despues de "Cambiar de usuario": el pagare tiene que
      salir (es el camino exacto que fallaba)
- [ ] Prestamo diferido: crear con "capital desde la 4", corregirlo sin tocar
      nada y verificar que la tabla NO se mueve
- [ ] Correo: seguir `docs/CORREO-GMAIL.md` con la cuenta del negocio y mandar
      la prueba
- [ ] Confirmar que el icono nuevo aparece en la barra de tareas y el escritorio
      (si queda el viejo: `ie4uinit.exe -show`)

### Deuda conocida (no bloquea)
- [ ] Las vistas que NO se suscriben a eventos del ViewModel (listas, formularios)
      siguen sin ciclo de vida explicito. No hacen dano —no abren ventanas— pero
      el dia que una lo haga, hay que engancharla con el mismo patron de
      Reenganchar/Desenganchar

## Ronda de correcciones y cierre de PrestControl (2026-07-30)

- [x] Panel y Reportes visibles en el sidebar del POS
- [x] Una sola base: las tablas del POS pasan a facontrol_db con prefijo pos_ (024)
- [x] Roles y permisos del POS-500 en la pantalla de Usuarios
- [x] Historial acotado por modulo, con filtro y columna de modulo (025)
- [x] Comprobante fiscal a la derecha en el detalle del prestamo
- [x] Seccion "Impresion del ticket" en Configuracion del POS (impresora, vista previa, copias)
- [x] Instalador con los tres prerequisitos adentro
- [x] Expediente digital tambien para prestamos (026)
- [x] Contratos de PrestControl con su expediente
- [x] Pagare e intimacion archivados solos al imprimirlos

### Pendiente de probar a mano
- [ ] Contratos: subir un contrato firmado, abrirlo con doble clic, bajar el ZIP
- [ ] Imprimir un pagare y verificar que aparece solo en el expediente
- [ ] Imprimir una intimacion y lo mismo
- [ ] POS: elegir la impresora del mostrador y cobrar sin que pida guardar PDF

## POS-500 integrado a la suite (2026-07-30)

- [x] `ModoApp.Pos500` como cuarto modo, habilitado con el código 5 de la licencia
- [x] Base propia `pos500_db`, creada sola al entrar al modo por primera vez
- [x] 022: permisos y roles del punto de venta dentro de la base compartida
- [x] 023: la auditoría acepta la acción `anular`
- [x] Models, Data, Services e impresión portados a `FAControl.*.Pos`
- [x] La auditoría de una venta entra en la misma transacción aunque viva en otra base
- [x] Las 9 pantallas dentro del shell, con un solo login y los permisos de la suite
- [x] Tickets, reimpresión y cierre de caja enganchados
- [x] Respaldo automático de las dos bases
- [x] Instalador 1.7.0

### Pendiente de probar a mano
- [ ] Recorrer el punto de venta con el guion de pruebas (vender, anular, cuadrar, imprimir)
- [ ] Confirmar que un Cajero ve solo lo suyo y un Supervisor ve todo

## Pedidos del cliente 2026-07-29

### FAControl (la suite)
- [x] Botón de ayuda con el teléfono del desarrollador (849-438-0242) en el launcher y en cada módulo
- [x] Casilla de arranque directo: abrir siempre el mismo módulo, apagable desde Configuración
- [x] Siete códigos con activación POR MÓDULO; los de módulo solo se piden al terminar la prueba
- [x] Código 7 "eliminar todo" (sin respaldo) con palabra de confirmación y doble aviso
- [x] Usuario Programador por defecto (`Yub`) sembrado con el esquema, sin saltarse el wizard inicial
- [x] AutoControl retirado; POS-500 ocupa su lugar en el launcher como producto a la venta
- [x] Instalador con prerequisitos opcionales (MySQL / AnyDesk / Google Drive) + icono
- [x] Documento de cómo interconectar 3 PC contra una 4ta como servidor MySQL
- [x] Guía de pruebas para dar el visto bueno antes del instalador definitivo

### PrestControl
- [x] Comprobante fiscal probado con la autorización real de la DGII (B01, 15 números, vence 31/12/2027)
- [x] Método de amortización **abierto (solo interés)**: lo necesitaban 7 de los 10 préstamos reales
- [x] Cartera real cargada (10 clientes) con informe de inconsistencias del listado
- [x] Aislamiento por estancia verificado contra MySQL (clientes separados; usuarios/roles/permisos compartidos)

### Pendiente del cliente (no del desarrollo)
- [ ] Confirmar con Familia Almonte las 8 dudas del listado de préstamos
      (ver `FAControl_CarteraReal_Informe_v1_2026-07-30.md`, sección 7)
- [ ] Dejar los instaladores de AnyDesk, MySQL y Google Drive en `installer\prerequisitos\`
- [ ] Decidir si la licencia se cobra por sistema o por PC (relevante para las 4 PC en red)

## ✅ Pedidos del cliente 2026-07-27 (COMPLETO)

### FAControl (los tres modos)
- [x] 4 códigos digitables en el launcher: prueba de 14 días, activación, recuperar acceso, restablecer todo
- [x] Licencia local firmada (`licencia.json` + marca en el registro); códigos solo hasheados en el binario
- [x] Códigos documentados en `Freelancer - Claude Save\docs\Done\FAControl_CodigosDeActivacion_v1_2026-07-27.md` (NO va al repo)
- [x] Rol **Programador** (017): autoridad total, invisible e intocable para el Admin; solo otro Programador lo crea

### DealControl
- [x] Grids con alto fijo, columnas por contenido y scroll horizontal real
- [x] Panel: textos legibles en modo noche (la tabla de movimientos usaba TextBlocks sin estilo)
- [x] Ficha de cliente propia del dealer (transferido / cobrado / pendiente / vehículos) + grid de sus vehículos con "Ver ficha"
- [x] Gráficos en Panel (6 meses de ventas vs alquiler + torta del inventario) y en Reportes (origen del dinero + por vendedor)
- [x] Expediente digital (018): subida múltiple, vista lista/cuadrícula, abrir/guardar/re-ubicar/eliminar, ZIP y respaldo
- [x] Factura: reemplazar por la firmada y escaneada
- [x] **Instalador 1.5.0** self-contained + todas las migraciones (sin rollback ni seeds)

- Nota: **AutoControl sigue de lado** por pedido del cliente.

## ✅ Pedidos del cliente 2026-07-25 (COMPLETO)

### PrestControl
- [x] Pagaré: tasa en el texto principal; "Púrpura Datos" → nombre de la empresa
- [x] Factura/recibo con logo, empresa, RNC, teléfono y comprobante fiscal + Datos del negocio en Configuración
- [x] Reportes: total prestado y proyección a ganar
- [x] Comprobante fiscal DGII (012): registrar e-NCF del Facturador Gratuito o asignar de secuencia local con reserva atómica
- [x] Permisos por pantalla de vuelta (013): checkboxes por modo, precargados por el rol, sin mezclar estancias
- [x] Préstamo antiguo con fecha atrasada: autodetección + cuotas pagadas con recibos históricos

### DealControl
- [x] Panel principal propio (014), sin datos de PrestControl
- [x] Inventario ampliado (015): matrícula, año/chasis/color en el grid, ficha con comprador y reparaciones, PDF
- [x] Vendedor: no ve costos ni ganancias (solo modelo/marca/chasis/año/color/precio/nota); sí vende
- [x] Facturación: ver/imprimir con marca, cliente, vehículo y firmas
- [x] Financiamiento por plazos (016): inicial + N pagos, separación con 15 días de derecho, cobro con recibo RV-000001
- [x] Carta de compromiso y recibo de separación imprimibles
- [x] Contratos del dealer: expediente con cliente, vendedor, documentos, matrícula y estado de plazos
- [x] Reportes propios con comisiones por vendedor (% configurable)
- Nota: **AutoControl quedó de lado por pedido del cliente** en esta ronda.

## ✅ Roles por modo (COMPLETO — 2026-07-19)
- [x] Esquema: `usuario_modo_rol`, `rol.modo`, clave única `(nombre, modo)`, roles Encargado/Vendedor y permisos propios de Dealer/Auto (`inventario`, `inventario_editar`, `ventas`, `alquileres`, `gastos`) — migración 011 + espejo en 001
- [x] Auth: el login muestra el rol del modo en el que entró (no un rol global); `usuario_permiso` sigue siendo la unión efectiva
- [x] Usuarios UI: check "Administrador" + un ComboBox de rol por cada modo ("Sin acceso" = no entra); `GuardarRolesPorModoAsync` recalcula la unión atómicamente
- [x] Wiring: sidebar y services de Dealer/Auto usan los permisos nuevos (`Inventario/InventarioEditar/Ventas/Alquileres/Gastos`)
- [x] Migración 011 aplicada a `facontrol_db`; build sin warnings; 123 tests verdes; smoke SQL + harness del camino de escritura OK

## ✅ Aislamiento por estancia + acceso por modo (COMPLETO — 2026-07-18)
- [x] 3 dominios aislados de clientes (`cliente.ambito`), cédula única por ámbito; todas las lecturas de clientes scoped al modo activo
- [x] Aislamiento PrestControl ↔ AutoControl en Cobros, Contratos, Panel y Reportes (filtro `vehiculo_id` por modo)
- [x] Permisos de acceso por modo (`acceso_prestcontrol/dealercontrol/autocontrol`); puerta en el login; Admin siempre entra a todo
- [x] Clientes habilitado en los 3 modos; migración 010 + espejo en 001; build limpio; 114 tests unitarios verdes
- [ ] **Pendiente de verificación con MySQL arrancado**: aplicar `010_ambitos.sql` a `facontrol_db`, correr tests de integración (Data.Tests) y smoke (login rechazado sin acceso; clientes no se cruzan entre modos)
- Nota: ficha de cliente en Dealer/Auto muestra la sección de préstamos vacía (es de crédito); afinar si el cliente lo pide. Export a Excel aún no filtra por modo (acción manual de Admin).

## ✅ Tier 5 — DealerControl + AutoControl (COMPLETO)
- [x] 5.1 Dominio `vehiculo` (schema 001+008, modelo/repo/service, código V-0001, tests)
- [x] 5.2 Shell mode-aware + Inventario de vehículos (lista + formulario CRUD)
- [x] 5.3 DealerControl: venta al contado (VC-0001), rent a car (AL-0001, con devolución), gestión de importación (ledger de gastos)
- [x] 5.4 AutoControl: crédito vehicular = `prestamo` con `vehiculo_id` (garantía), reusa amortización/cuotas/cobros/pagaré; al financiar el vehículo pasa a vendido
- [x] Migración 009 + reorden de `vehiculo` en 001; 114 tests verdes; flujos atómicos verificados
- Pendiente de pulido (para revisión de Yuber): paletas por modo (hoy usan el acento global indigo), inicial/enganche en crédito vehicular, panel/dashboard propio de Dealer y Auto.

## ✅ Tier 4 — Cobranza y comunicación (COMPLETO)
- [x] Fix filtro por usuario en Reportes (backfill `pago.created_by` — migración 007)
- [x] Reporte por cliente (individual y global) imprimible
- [x] Fix responsive: textos/dígitos ya no se cortan al escalar en cada pantalla
- [x] Almacén de contratos con vista previa lateral del pagaré
- [x] Datos del negocio configurables + doc NCF/DGII
- [x] Recordatorios de cobro por Gmail (SMTP + DPAPI) — cliente y dueño; WhatsApp diferido y documentado
- [x] Respaldo automático cada N días/meses
- [x] Intimación de pago imprimible para cuotas vencidas (no "mandamiento" — ver doc)

## ✅ Fase 2 — Clientes (COMPLETA)
- [x] Lista con búsqueda por nombre/cédula/teléfono + agregados (préstamos activos, saldo)
- [x] Ficha: 5 métricas + contacto + préstamos del cliente + doble click al detalle
- [x] Formulario nuevo/editar con validación inline (cédula normalizada a 000-0000000-0)
- [x] Soft delete protegido: no se elimina un cliente con préstamos activos
- [x] Auditoría de crear/modificar/eliminar
- [x] "+ Nuevo préstamo" desde la ficha preselecciona el cliente en el wizard
- [x] Fix: LoginWindow crece con el contenido (botón cortado en el wizard inicial)

## ✅ Fase 1 — Cimientos (COMPLETA)
- [x] Solución `.sln` con 8 proyectos src + 2 de tests, regla de dependencias respetada
- [x] `App.config` externo con cadena de conexión (Dev: root local)
- [x] `001_create_schema.sql` ejecutado en MySQL local (8 tablas) + seed + rollback
- [x] `ConexionFactory` (CConexion adaptado: async, config externa, sin UI)
- [x] Autenticación BCrypt cost 12: wizard de cuenta inicial + login + rate-limiting (5 intentos → 5 min)
- [x] `SesionActual` estático simplificado (Id, Username, Nombre, LoginAt, SesionId)
- [x] `AuditoriaService` funcional (con variante transaccional para operaciones multi-paso)
- [x] `MainWindow` con sidebar navegable (8 secciones)
- [x] DESIGN.md aplicado: paleta, tipografía, estilos de botón/input/card/sidebar, MoneyConverter, DateConverter
- [x] `PTV300-PATTERNS.md` documentado

## ✅ Fase 3 — Préstamos y amortización (COMPLETA)
- [x] `AmortizacionService`: interés simple dominicano (default) + sistema francés (40 tests)
- [x] `CuotaEstadoCalculator` (semáforo) con 100% de ramas cubiertas
- [x] `docs/AMORTIZATION.md` con la matemática y la decisión de convención de tasa
- [x] `PrestamoRepository` + `ClienteRepository` + `ContadorRepository` (`SELECT ... FOR UPDATE`)
- [x] `PrestamoService.CrearAsync`: transacción atómica contador → prestamo → N cuotas → auditoría
- [x] Generación de `codigo` P-0001 vía tabla `contador`
- [x] `PrestamoService.CancelarAsync`: cuotas impagas → 'cancelada' (nunca se borran)
- [x] Wizard "Nuevo préstamo" con vista previa de amortización EN VIVO + resumen
- [x] Lista de préstamos (búsqueda, agregados por SQL, pills de estado)
- [x] Detalle de préstamo (métricas, contrato, tabla de cuotas con semáforo e indicador rojo en vencidas)
- [x] Navegación por páginas (ContentControl + DataTemplates): lista → detalle → cobros

## ✅ Fase 4 — Cobros (COMPLETA)
- [x] `PagoService`: pago exacto, abono parcial (interés primero), adelanto en cascada,
      liquidación anticipada (exonera interés futuro) — 17 tests de la lógica pura
- [x] `numero_recibo` atómico R-000001 (contador + FOR UPDATE, dentro de la transacción del cobro)
- [x] Transacción de cobro: cuotas FOR UPDATE → N pagos → update cuotas → estado préstamo → auditoría
- [x] Módulo Cobros: selector de préstamo activo, cuotas pendientes con semáforo,
      atajos (cuota completa / liquidar), preview de distribución, pagos recientes
- [x] Recibo 80mm como visual WPF (patrón imagen POS-400): vista previa + impresión (PrintVisual) + PDF (PdfSharp)
- [x] Tests de integración contra `facontrol_test`: flujo completo crear → abonar → adelantar → liquidar; cancelación

## ✅ Fase 5 — Dashboard (COMPLETA)
- [x] 4 KPIs: capital colocado, cobros del mes (delta vs mes anterior), clientes activos, morosidad RD$ + %
- [x] Panel de alertas de cobro con semáforo y botón "Cobrar" → Cobros preseleccionado
- [x] Gráfico de cobros diarios del mes (LiveChartsCore 2.0.5)
- [x] Últimos movimientos (10 pagos recientes)

## ✅ Fase 6 — Reportes, Historial y Configuración (COMPLETA)
- [x] Reporte "Ingresos por período" fiel al mockup (KPIs, barras apiladas por semana, desglose, export Excel)
- [x] Historial de auditoría con filtros por fecha, entidad y acción
- [x] Configuración: cambio de contraseña
- [x] Tamaño de texto Pequeño/Mediano/Grande (persistente, escala toda la UI)
- [x] Respaldo/restauración de BD (mysqldump/mysql, doble confirmación)
- [x] Export Excel completo (manual + automático cada N días, activable)
- [x] **Notificador de vencimientos** (pedido del cliente): aviso al iniciar + cambio de día,
      silenciado individual por cliente, activable en Configuración
- Nota: los "6 reportes" del plan original quedaron como el único mockup diseñado — más tipos a definir con el cliente (BLOCKERS #7). Importar desde Excel descartado (BLOCKERS #8).

## ✅ Fase 7 — Empaquetado y entrega (COMPLETA)
- [x] `dotnet publish` self-contained win-x64 (no requiere .NET en la PC del cliente)
- [x] Instalador Inno Setup 6 en español: `installer/Output/FAControl_Setup_1.0.0.exe`
- [x] `scripts/db/003_crear_usuario_dedicado.sql` (usuario `facontrol` con permisos mínimos)
- [x] `docs/INSTALL.md` (guía técnica) + `docs/MANUAL.md` (manual no técnico pantalla por pantalla)
- [x] Proyecto copiado a `Freelancer - Claude Save\`

## 📌 Mejoras futuras (post-entrega, si el cliente las pide)
- [ ] Logout que regrese al login sin cerrar la app (BLOCKERS #3)
- [ ] Pago compensatorio negativo con UI propia (hoy: corrección asistida por técnico)
- [ ] Más tipos de reportes (BLOCKERS #7)
- [ ] Empaquetar fuente Inter .ttf (hoy usa fallback Segoe UI)
- [ ] Datos del negocio (RNC, dirección, teléfono) configurables para el encabezado del recibo
- [ ] Logout que regrese al login sin cerrar la app (hoy cierra la app — decisión pendiente)
- [ ] Empaquetar fuente Inter .ttf (hoy usa fallback Segoe UI)
- [ ] Sidebar: marcar el ítem activo cuando la navegación no viene de un click (detalle/nuevo)
- [ ] Pago compensatorio negativo (corrección de errores) con nota obligatoria — regla definida, UI pendiente
