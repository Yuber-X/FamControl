# Manual de usuario — FAControl

**Familia Almonte Auto Import SRL**
Versión del programa: 2.7.3 · Fecha de este manual: 23 de septiembre de 2026

---

> ### 📷 Cómo usar los espacios para imágenes
>
> A lo largo del manual vas a encontrar bloques como este:
>
> ```
> ┌──────────────────────────────────────────┐
> │  📷 IMAGEN 00 — Descripción de la foto   │
> └──────────────────────────────────────────┘
> ```
>
> Cada uno lleva un **número** y dice **exactamente qué pantalla** hay que
> fotografiar. Guarda la captura con ese número (`imagen-00.png`) y pégala
> justo debajo del bloque.
>
> **Total de imágenes: 46.**

---

## Índice

1. [Qué es FAControl](#1-qué-es-facontrol)
2. [Cómo se instala](#2-cómo-se-instala)
3. [La primera vez que abres el programa](#3-la-primera-vez-que-abres-el-programa)
4. [El launcher: elegir en qué vas a trabajar](#4-el-launcher-elegir-en-qué-vas-a-trabajar)
5. [Entrar con tu usuario](#5-entrar-con-tu-usuario)
6. [Cómo está armada la pantalla](#6-cómo-está-armada-la-pantalla)
7. [PrestControl — préstamos](#7-prestcontrol--préstamos)
8. [DealControl — vehículos, ventas y alquileres](#8-dealcontrol--vehículos-ventas-y-alquileres)
9. [POS-500 — punto de venta](#9-pos-500--punto-de-venta)
10. [Pantallas que están en los tres modos](#10-pantallas-que-están-en-los-tres-modos)
11. [Respaldos: no perder la información](#11-respaldos-no-perder-la-información)
12. [Si algo sale mal](#12-si-algo-sale-mal)
13. [Palabras que vas a leer seguido](#13-palabras-que-vas-a-leer-seguido)

---

## 1. Qué es FAControl

FAControl es **un solo programa con tres oficinas adentro**. Cada oficina
sirve para un negocio distinto:

| | Se llama | Sirve para |
|---|---|---|
| 🟡 | **PrestControl** | Prestar dinero y cobrar las cuotas |
| 🔵 | **DealControl** | Vender y alquilar vehículos |
| 🟢 | **POS-500** | Vender en el mostrador (colmado, tienda) |

**Lo más importante que tienes que entender:**

> Las tres oficinas **NO comparten información**. Un cliente que cargaste en
> PrestControl **no aparece** en DealControl. Un producto del POS-500 **no
> existe** en las otras dos. Es a propósito: son tres negocios distintos.
>
> Lo único que sí se comparte son **los usuarios** (las personas que entran al
> programa) y **qué puede hacer cada uno**.

Todo funciona **en esta computadora**. No hace falta internet para trabajar
(solo para instalar y para subir los respaldos a la nube, si quieres).

---

## 2. Cómo se instala

La instalación está explicada paso por paso en el otro documento:
**`INSTALL.md` — Guía de instalación**. Ahí está todo: qué programas hacen
falta, en qué orden se instalan y qué poner en cada pantalla.

Este manual arranca **después** de que el programa ya está instalado.

**Para actualizar a una versión nueva no hay que reinstalar nada.** Se corre el
archivo `FAControl_Update` y listo: reemplaza solo el programa y **no toca la
base de datos**. Los clientes, préstamos, cobros, vehículos, ventas, la
contraseña y los documentos escaneados quedan igual. Si el programa está
abierto, lo cierra solo y lo vuelve a abrir al terminar.

> 💡 La primera vez que abres FAControl después de actualizar puede **tardar
> unos segundos más**: está acomodando la base de datos sola. Es normal y pasa
> una sola vez.

---

## 3. La primera vez que abres el programa

### 3.1. Se crea la base de datos

La primera vez, FAControl pregunta si quiere crear su base de datos, que es
donde se guarda toda la información. **Responde que Sí.** Tarda unos segundos.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 01 — Mensaje "La base de datos todavía no existe    │
│     en este equipo. ¿Quieres crearla ahora?"                   │
└────────────────────────────────────────────────────────────────┘
```

Cuando termina aparece **"Base de datos creada correctamente"**.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 02 — Mensaje "Base de datos creada correctamente"   │
└────────────────────────────────────────────────────────────────┘
```

### 3.2. Se crea la primera cuenta

Después el programa pide crear la **primera cuenta**, que va a ser la del
dueño (administrador). Te pide:

- **Usuario** — el nombre corto con el que vas a entrar (por ejemplo `admin`)
- **Nombre** — tu nombre completo, el que se ve arriba a la izquierda
- **Contraseña** — mínimo 8 caracteres, escrita **dos veces** para confirmar

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 03 — Pantalla de "Crear cuenta inicial" con los     │
│     campos usuario, nombre, contraseña y confirmación          │
└────────────────────────────────────────────────────────────────┘
```

> ⚠️ **Anota esa contraseña en un lugar seguro.** No hay recuperación por
> correo ni por teléfono. Si se pierde, hay que llamar al desarrollador.

### 3.3. Se activan las oficinas

Cada oficina se **activa con un código** que entrega el desarrollador. Una
oficina sin activar se ve en gris y no se puede abrir.

Para activarla, en el launcher aprieta el botón de **activación** y escribe el
código.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 04 — Ventana de activación pidiendo el código       │
└────────────────────────────────────────────────────────────────┘
```

---

## 4. El launcher: elegir en qué vas a trabajar

Cada vez que abres FAControl aparece primero el **launcher**: la pantalla que
te deja elegir en cuál de las tres oficinas vas a trabajar.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 05 — Launcher completo, con las tres tarjetas       │
│     (PrestControl dorado, DealControl azul, POS-500 verde)     │
└────────────────────────────────────────────────────────────────┘
```

**Haz clic en la tarjeta** de la oficina donde vas a trabajar. Eso es todo.

**Arriba a la derecha** está la **versión** de FAControl (por ejemplo *Versión
2.7.3*). Es lo primero que hay que mirar si una computadora se comporta distinto
que otra: casi siempre es que no se actualizó. Si esa computadora está más
atrasada que otra de la red, FAControl además **lo avisa al abrir**.

> 💡 **Para cambiar de oficina** más tarde: cierra sesión (arriba a la
> izquierda, en tu nombre) y vuelves al launcher.

---

## 5. Entrar con tu usuario

Después de elegir la oficina, el programa pide tu usuario y tu contraseña.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 06 — Pantalla de inicio de sesión (login)           │
└────────────────────────────────────────────────────────────────┘
```

**Si te equivocas 5 veces seguidas**, el programa bloquea el ingreso durante
**5 minutos**. Es a propósito: evita que alguien pruebe contraseñas hasta
acertar. Espera y vuelve a intentar.

### El aviso de pagos vencidos

Apenas entras, si algún cliente **se pasó de su fecha de pago**, aparece un
aviso con el nombre, cuánto debe y desde cuándo. Ciérralo con **OK**; si sigue
habiendo atrasos, vuelve a salir la próxima vez que entres.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 07 — Ventana de aviso de pagos vencidos             │
└────────────────────────────────────────────────────────────────┘
```

---

## 6. Cómo está armada la pantalla

Todas las oficinas se ven igual por dentro. Siempre hay tres partes:

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 08 — Pantalla principal completa, señalando con     │
│     flechas: (A) barra lateral, (B) tu usuario, (C) contenido  │
└────────────────────────────────────────────────────────────────┘
```

**(A) La barra lateral (izquierda).** El menú. Cada botón lleva a una
pantalla distinta. **Los botones que no ves es porque no tienes permiso** para
esa pantalla — no es un error.

**(B) Tu usuario (arriba a la izquierda).** Tu nombre y tu rol. Desde ahí
también se cierra la sesión.

**(C) El contenido (el resto).** La pantalla en la que estás trabajando.

### El modo oscuro

FAControl tiene modo claro y modo oscuro. Se cambia en **Configuración →
Apariencia**. Elige el que te canse menos la vista.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 09 — La misma pantalla en modo claro y en modo      │
│     oscuro, una al lado de la otra                             │
└────────────────────────────────────────────────────────────────┘
```

---

## 7. PrestControl — préstamos

La oficina de prestar dinero.

### 7.1. Panel

Lo primero que ves. Es el resumen del negocio **de un vistazo**:

- **Capital colocado** — cuánta plata tienes prestada en la calle
- **Cobros del mes** — cuánto entró este mes
- **Clientes activos** — cuántas personas te deben
- **Morosidad** — cuánto está vencido y sin pagar

Abajo hay un gráfico con los cobros del mes y la lista de **a quién hay que
cobrarle hoy**.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 10 — Panel de PrestControl completo, con las 4      │
│     tarjetas de arriba y el gráfico                            │
└────────────────────────────────────────────────────────────────┘
```

### 7.2. Clientes

La lista de las personas a las que les prestas.

**Para agregar uno nuevo:** botón **Nuevo cliente**, arriba a la derecha. Lo
obligatorio es la **cédula**, el **nombre** y el **apellido**. El teléfono no
es obligatorio, pero conviene ponerlo: es con lo que después los llamas.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 11 — Lista de clientes con el buscador arriba       │
└────────────────────────────────────────────────────────────────┘
```

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 12 — Formulario de cliente nuevo, vacío             │
└────────────────────────────────────────────────────────────────┘
```

**Para ver la ficha de un cliente:** doble clic sobre su fila. Ahí ves todos
sus préstamos, lo que debe y sus documentos.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 13 — Ficha de un cliente con sus préstamos          │
└────────────────────────────────────────────────────────────────┘
```

> ⚠️ La cédula **no se puede repetir**. Si el programa avisa que ya existe,
> es que esa persona ya está cargada: búscala en la lista en vez de crearla
> de nuevo.

#### El historial de pago

En la ficha, arriba de los datos de contacto, hay un recuadro con una **franja
de color** que contesta lo primero que uno se pregunta cuando alguien vuelve a
pedir: *¿este ya me pagó antes, y cómo?*

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 14 — Ficha del cliente mostrando el recuadro de     │
│     historial de pago con su franja de color                   │
└────────────────────────────────────────────────────────────────┘
```

Dice tres cosas:

1. **La calificación**, con color
2. **Cuántas cuotas pagó en fecha** de las que ya terminó de pagar
3. **Sus contratos**: cuántos saldó, cuántos tiene abiertos y desde cuándo es
   cliente

| Calificación | Qué significa |
|---|---|
| 🟢 **Excelente pagador** | 95% o más de las cuotas en fecha y hoy no debe nada |
| 🔵 **Buen pagador** | Cumple, con algún atraso suelto y chico |
| 🟡 **Pagador irregular** | Menos del 70% en fecha, o se atrasa más de una semana en promedio |
| 🔴 **Riesgoso** | **Hoy tiene cuotas vencidas**, o alguna vez se atrasó más de 30 días |
| ⚪ **Sin historial** | Todavía no terminó de pagar ninguna cuota |

**No hay nada que cargar:** el programa lo saca solo de los préstamos, las
cuotas y los pagos que ya están cargados.

> 💡 **Lo de hoy pesa más que lo de antes.** Un cliente que siempre pagó bien
> pero en este momento debe una cuota aparece como **Riesgoso**. Es a propósito:
> de nada sirve decir "buen pagador" de alguien que está debiendo ahora mismo.

> ⚠️ Un cliente **Sin historial** no es un mal cliente: es uno nuevo, o uno que
> tiene préstamos abiertos pero todavía no terminó de pagar ninguna cuota
> completa. El programa no inventa una nota cuando no tiene con qué juzgarlo.

### 7.3. Nuevo préstamo

Acá se arma un préstamo. Se llena en orden:

1. **Elige el cliente** (si no está, hay que crearlo primero)
2. **Monto** — cuánta plata le prestas
3. **Tasa de interés** — el porcentaje por período
4. **Cantidad de cuotas** — en cuántas veces lo va a pagar
5. **Modalidad** — diaria, semanal, quincenal o mensual
6. **Método de cálculo** — ver el cuadro de abajo
7. **Fecha de la primera cuota**
8. **Fecha del préstamo** — el día que el cliente **recibió el dinero**. Viene
   puesta en hoy; en un préstamo viejo que estás cargando, ponle la fecha
   original. Es la que sale en el pagaré del préstamo abierto

A medida que escribes, **abajo aparece la tabla de cuotas** con lo que va a
pagar en cada una. Revísala con el cliente **antes** de guardar.

#### Los seis métodos de cálculo

Debajo del combo, el programa explica en una línea el que elegiste. En corto:

| Método | Cómo paga el cliente | Cuándo usarlo |
|---|---|---|
| **Interés fijo (dominicano)** | Cuota siempre igual. El interés se saca sobre el monto prestado | Es el de siempre y el que viene puesto |
| **Sistema francés** | Cuota siempre igual, pero el interés se saca sobre lo que falta | Cuando quieres que la cuota no cambie y el interés baje solo |
| **Abierto (solo interés)** | Paga **solo el interés** todos los meses; el capital queda abierto | Montos grandes "a sola firma", que se renuevan |
| **Interés fijo primero, capital después** | Los primeros meses solo interés; después empieza a bajar el capital | El trato de los clientes viejos (ver abajo) |
| **Interés fijo primero, capital después (abierto a abonos)** | Igual que el anterior, pero si abona a capital, las cuotas que faltan bajan | Clientes que traen abonos grandes cuando pueden (ver abajo) |
| **Préstamo abierto (interés mensual, abonos a capital)** | Paga el interés cada mes y abona a capital cuando quiere; **no tiene cuotas pactadas** | El trato abierto: montos grandes que el cliente va bajando a su ritmo |

#### Préstamo abierto (interés mensual, abonos a capital)

Es el préstamo **sin cuotas**: el cliente paga el interés del mes y abona a
capital **cuando quiera y cuanto quiera**. Por eso, al elegirlo:

- **La cantidad de cuotas desaparece** (vuelve si eliges otro método) y en su
  lugar aparece un recuadro con dos cosas:
  - **Meses: 36 o 48.** Es el plazo con el que el sistema arma los vencimientos
    para cobrar el interés y con el que calcula el total del pagaré.
  - **Tiene fecha límite** (un interruptor, apagado de fábrica). Apagado, el
    préstamo **no tiene fecha de vencimiento**: esos meses son solo la proyección
    interna y el papel no los menciona. Encendido, esos meses **son el plazo
    pactado**: debajo se ve en qué fecha vence, y esa fecha sale en el pagaré y
    en el acta.
- **El pagaré sale sin cuadro de cuotas:** solo el monto prestado, la tasa, el
  **total a pagar**, la **fecha del préstamo** y —si se pactó— la **fecha
  límite**, más una línea que aclara que el total baja si el cliente abona antes.
  Sin fecha límite, el papel lo dice: *"el capital se salda cuando el deudor lo
  abone"*.
- **En Cobros** se muestra **solo la cuota que estás cobrando**, no una lista de
  meses que nadie pactó.
- **En el detalle del préstamo** se ven **solo los pagos hechos**. Lo que falta
  está arriba, en *Saldo pendiente*, y baja con cada abono.
- Cada abono baja el capital, el interés de los meses siguientes y el capital que
  queda para el final.

> 💡 Este método se guarda igual que antes en la base de datos: los préstamos
> creados con él siguen abriéndose sin problema.

#### Interés fijo primero, capital después

Es el que pidieron los clientes de siempre: *"tasa fija de 6 meses, y del 7 en
adelante cambia según el capital que dejaron"*.

Funciona así:

- Las **primeras cuotas son solo interés**. El cliente paga lo mismo todos los
  meses y lo que debe no baja.
- **Desde la cuota que elijas**, cada cuota lleva además un **abono a capital
  fijo**. Como la deuda empieza a bajar, el interés también baja, y **la cuota
  va bajando mes a mes** hasta saldar todo.

Ejemplo real — RD$150,000 al 5% mensual, 18 cuotas, capital desde la 7:

| Cuota | Interés | Abono a capital | **Paga** | Le queda debiendo |
|---|---|---|---|---|
| 1 a 6 | 7,500 | 0 | **7,500** | 150,000 |
| 7 | 7,500 | 12,500 | **20,000** | 137,500 |
| 8 | 6,875 | 12,500 | **19,375** | 125,000 |
| … | … | … | … | … |
| 18 | 625 | 12,500 | **13,125** | 0 |

Cuando eliges este método aparece un recuadro con dos opciones:

- **Que lo decida el sistema** — usa un tercio del plazo como meses de solo
  interés (con 18 cuotas, arranca el capital en la 7)
- **Elegir la cuota** — lo escribes tú el número exacto, que es lo normal cuando
  ya lo hablaste con el cliente

**Ojo con qué número va ahí:** es la cuota en la que **empieza a cobrarse el
capital**, no la última de solo interés. Para que el cliente pague seis meses de
puro interés, el número es **7**.

Debajo, el programa te dice en palabras lo que va a pasar: *"Cuotas 1 a 6: solo
interés. Desde la 7 se agrega el abono a capital (12 cuotas para saldar)."*
Léelo antes de guardar: es la forma más rápida de confirmar que entendió lo
mismo que tú.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 15 — El recuadro de "¿desde qué cuota se cobra el   │
│     capital?" con la tabla de cuotas abajo                     │
└────────────────────────────────────────────────────────────────┘
```

> 💡 **La diferencia con el Abierto:** en el abierto el capital nunca se paga
> hasta que el cliente decida saldarlo. Acá **sí se termina de pagar**, en la
> fecha pactada.

> 💡 **La diferencia con el Francés:** en el francés la cuota es siempre la
> misma. Acá **la cuota va bajando** desde que arranca el capital.

#### Los dos métodos abiertos a abonos

Son para el cliente que *"trae hasta 500,000 y necesita que se reste al capital
y se reduzca el interés del mes siguiente"*. En los dos:

- El interés de cada cuota se saca **sobre lo que el cliente todavía debe**.
- Lo que paga de **interés no baja la deuda**. Solo la bajan los **abonos a
  capital**.
- Cuando abona, el programa **recalcula las cuotas que todavía no vencen**. Las
  que ya vencieron o ya tienen algo cobrado no se tocan.

La diferencia está en **qué se ajusta** después del abono:

| Método | Después de un abono… |
|---|---|
| **Interés fijo primero, capital después (abierto)** | El préstamo termina **en la misma fecha**, pero cada cuota **paga menos** |
| **Préstamo abierto (interés mensual)** | Bajan el interés de los meses que siguen y el **capital que queda para el final** |

**Ejemplo real** — RD$1,000,000 al 5% mensual, 13 cuotas, 6 meses de solo
interés. En el mes 7 el cliente trae RD$550,000: la cuota y un abono.

| Mes | Interés | Abono a capital | **Paga** | Le queda debiendo |
|---|---|---|---|---|
| 1 a 6 | 50,000.00 | 0 | **50,000.00** | 1,000,000.00 |
| 7 | 50,000.00 | 500,000.00 | **550,000.00** | 500,000.00 |
| 8 | 25,000.00 | 83,333.33 | **108,333.33** | 416,666.67 |
| 9 | 20,833.33 | 83,333.33 | **104,166.66** | 333,333.34 |
| … | … | … | … | … |
| 13 | 4,166.67 | 83,333.35 | **87,500.02** | 0.00 |

Desde el mes 8 el interés se saca sobre 500,000 y no sobre el millón.

Con el **préstamo abierto**, en cambio, el cliente paga solo el interés del mes
—nada de capital— hasta que decide abonar. Cada abono baja el capital pendiente,
así que el interés del mes siguiente es menor y el capital que queda para el
final también.

El recuadro de **¿desde qué cuota se cobra el capital?** aparece con el método
**interés fijo primero, capital después** (cerrado y abierto). En el préstamo
abierto no: ahí nunca hay abono de capital pactado.

> ⚠️ **Estos dos métodos no cambian los préstamos que ya existen.** Un préstamo
> hecho con otro método sigue funcionando como el día que se firmó.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 16 — Pantalla de nuevo préstamo con la tabla de     │
│     cuotas calculada abajo                                     │
└────────────────────────────────────────────────────────────────┘
```

Al guardar, el programa ofrece **imprimir el pagaré** (el papel que firma el
cliente).

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 17 — Vista previa del pagaré, listo para imprimir   │
└────────────────────────────────────────────────────────────────┘
```

#### Importar préstamos desde un documento

Si ya tienes los préstamos escritos en otro lado —una lista en PDF, un pagaré, un
Word, una hoja de Excel o la foto de un papel—, no hace falta teclearlos uno por
uno. En el menú, **Importar préstamos**.

1. Arriba, elige el tipo de archivo: **PDF**, **Word**, **Excel** o **Foto**.
2. FAControl lee el documento y **llena los campos** con lo que encuentra.
3. Revisa **cada aviso** y corrige o confirma.
4. Aprieta **Registrar cliente y préstamos**.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN — Importar préstamos con un cliente cargado y avisos │
└────────────────────────────────────────────────────────────────┘
```

**Qué documentos reconoce:**

| Documento | Qué trae |
|---|---|
| Fichas de clientes (Nombre, Cédula, Capital, Porcentaje, Cuotas…) | Clientes y préstamos, **varios en el mismo archivo** |
| Pagaré notarial | El deudor completo y el préstamo |
| Pagaré con su tabla de cuotas | El préstamo y el nombre y la cédula del deudor |
| Tabla de amortización | **Solo el préstamo**: los datos del cliente los llenas tú en la misma pantalla |
| Datos de un cliente solo (Nombre, Cédula, Dirección…) | **Solo el cliente**: los campos del préstamo quedan libres para llenarlos |
| La **plantilla de Excel** de FAControl | Todo, y **exacto** |

**El cliente en un archivo y el préstamo en otro.** Carga el primero y, con el
cliente todavía sin registrar, aprieta otra vez el botón del tipo del segundo
archivo. FAControl pregunta qué hacer con él:

| Opción | Qué hace |
|---|---|
| **Completar a *(cliente en pantalla)*** | Lo que traiga el archivo llena los campos de ese cliente y de su préstamo |
| **Agregar sus clientes a la lista** | Suma los clientes del archivo. Si alguno tiene la misma cédula que uno sin registrar, lo completa en vez de repetirlo |
| **Empezar de nuevo con este archivo** | Descarta lo que no registraste y carga solo el nuevo |

Y una casilla: **Reemplazar los datos que ya están escritos**. Sin marcar (lo
normal), solo se llenan los campos **vacíos**: lo que ya escribiste o confirmaste
no se toca. Marcada, lo que traiga el archivo nuevo pisa lo que haya. En los dos
casos, lo que llega del segundo archivo trae **sus propios avisos** y hay que
revisarlo igual (si el segundo es una foto, sus números se confirman aunque el
primero fuera un PDF).

**Los dos avisos:**

| Aviso | Qué significa | Qué hacer |
|---|---|---|
| ⚠ amarillo | Hay un dato, pero no cuadra, se leyó dudoso o salió de una foto | Compáralo con el papel. Si está bien, **Confirmar**; si no, corrígelo |
| ⓘ gris | Falta el dato | Llénalo |

Debajo de cada aviso está **escrito** qué pasa, por ejemplo: *"El documento anota
16,000 de interés, pero el 2% de 400,000 es 8,000. Cuadraría con una tasa de 4% o
con un capital de 800,000."* **Registrar** no se habilita hasta que no quede
ningún aviso pendiente. Si cambias un valor, ya cuenta como revisado.

**Varios clientes en un documento.** Arriba hay dos contadores: *"Cliente 2 de
10 — Faltan 8 por registrar"* y *"Préstamo 1 de 2 de este cliente"*. Registras un
cliente y el programa pasa solo al siguiente. Con **Omitir cliente** saltas uno
que no quieres cargar.

**Un cliente que ya existe.** Si la cédula ya está en FAControl, la pantalla lo
avisa: los préstamos se le agregan a ese cliente y sus datos no se tocan.

**Un préstamo repetido.** Si al registrar, el cliente ya tiene un préstamo
**idéntico** (mismo capital, tasa, cuotas, frecuencia, método y fecha del primer
pago; lo típico es importar dos veces el mismo papel), FAControl lo avisa antes
de guardar:

| El préstamo que ya existe… | Qué puedes hacer |
|---|---|
| **No tiene cobros** | **Sobrescribirlo** (Sí): el viejo se elimina —queda 15 días en Reciclaje por si hay que restaurarlo— y se registra el importado. O **cancelar** (No): no se guarda nada |
| **Ya tiene cobros** | Solo cancelar: sobrescribirlo borraría sus pagos y recibos. Si es el mismo préstamo, quítalo de la importación con **Quitar este préstamo** |

> 💡 Sobrescribir necesita el permiso de **eliminar préstamos**.

**Cancelar.** Si elegiste el documento o la foto equivocada y ya se llenaron los
campos, aprieta **Cancelar** (abajo): pregunta y limpia toda la pantalla para
empezar de nuevo. Lo que ya registraste queda guardado.

**Contratos.** **Imprimir contratos** se habilita apenas el cliente y sus
préstamos tienen los datos completos. Al apretarlo, **primero se registra** el
cliente con sus préstamos (te lo pregunta), para que el contrato salga con su
código y quede guardado en el expediente. Después se abre la **vista previa**:

- A la izquierda, los **tres contratos** (Pagaré, Pagaré notarial y Pagaré
  notarial + cuotas), cada uno con su **casilla**. Marca el que quieres imprimir,
  o varios. Haz clic en el nombre para verlo a la derecha.
- Si el cliente tiene **varios préstamos**, arriba aparecen también, con casilla.
- **Imprimir** manda todo lo marcado de una vez (eliges la impresora una sola vez).

La importación de ese cliente termina al **Registrar** o al **Imprimir
contratos**, y el programa pasa al siguiente.

> ⚠️ **Fotos: lee cada número con el papel en la mano.** El reconocimiento de
> texto puede confundir números (un 1 con una I, un 0 con una O). Por eso **todo
> número que sale de una foto hay que confirmarlo**, aunque se vea bien.
>
> Para equivocarse menos, la foto se lee con **dos lectores de texto distintos**
> y FAControl compara lo que leyó cada uno:
>
> | El aviso dice | Qué significa |
> |---|---|
> | *"Los dos lectores leyeron lo mismo"* | Buena señal. Igual confírmalo con el papel |
> | *"OJO: los dos lectores NO coinciden. Uno leyó X y el otro Y"* | **Ese es el número a mirar.** Corrígelo si hace falta |
> | *"Este dato solo lo encontró uno de los dos lectores"* | Revísalo con más cuidado |
>
> Arriba de la pantalla, un resumen dice en cuántos números coincidieron. Una
> **captura de pantalla** o un **PDF** se leen mucho mejor que una foto de una
> pantalla.

> 💡 **La forma exacta: la plantilla de Excel.** Con **Descargar plantilla de
> Excel** te llevas una hoja lista para llenar: una fila por préstamo, el método y
> la frecuencia de una lista, y una hoja *"Cómo llenar"* con un ejemplo. Los
> números se leen como números: no hay nada que adivinar.

> 💡 Lo que el papel decía y no tiene campo —pagos anotados, aclaraciones— queda
> en las **notas del préstamo**. Los pagos anotados **no se registran solos**:
> se cargan después en Cobros, el día que se hicieron.

### 7.4. Préstamos

La lista de todos los préstamos. Cada fila tiene un **color** que dice cómo
va:

| Color | Qué significa |
|---|---|
| 🟢 Verde | Al día |
| 🟡 Amarillo | Vence en los próximos 7 días |
| 🟠 Naranja | Vencido hace 1 a 15 días |
| 🔴 Rojo | En mora — más de 15 días sin pagar |
| ⚪ Gris | Ya pagado o cancelado |

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 18 — Lista de préstamos con filas de varios colores │
└────────────────────────────────────────────────────────────────┘
```

Doble clic en una fila abre el **detalle**: todas las cuotas, cuáles están
pagadas y cuánto falta.

En la tabla de cuotas, la columna **Abonado** dice **cuánto de esa cuota fue a
capital**, ya descontado el interés. Una cuota en la que el cliente pagó solo el
interés muestra 0 en *Abonado*. Lo cobrado en total está arriba, en *Pagado*.

Una cuota que quedó pagada gracias a un **abono a capital** sale **Pagada**,
aunque se haya cobrado menos que su total: su interés se perdonó. Tampoco cuenta
en el **saldo pendiente**.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 19 — Detalle de un préstamo con su tabla de cuotas  │
└────────────────────────────────────────────────────────────────┘
```

### 7.5. Cobros

**La pantalla que más vas a usar.** Acá se anota la plata que entra.

1. **Busca el cliente** o el préstamo
2. **Elige la cuota** que está pagando
3. **Escribe cuánto paga** — puede ser la cuota completa o una parte
4. **Elige cómo paga** — efectivo, transferencia, cheque u otro
5. Aprieta **Registrar pago**

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 20 — Pantalla de cobros con un pago cargado         │
└────────────────────────────────────────────────────────────────┘
```

El programa **imprime el recibo** solo. Ese papel es del cliente.

En el recibo, **"Saldo restante (capital)"** es el **capital** que el cliente
todavía debe, sin los intereses de las cuotas que faltan. Es a propósito: el
interés de un mes que aún no llegó no se debe todavía, y sumarlo hacía que el
papel dijera un número mucho más grande que lo prestado.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 21 — Recibo de pago (vista previa o impreso)        │
└────────────────────────────────────────────────────────────────┘
```

> ⚠️ **Un pago registrado no se borra nunca.** Si te equivocaste, no busques
> el botón de eliminar: no existe, y es a propósito. La plata ya se movió y
> el recibo ya está en la mano del cliente. Llama al desarrollador.

Al elegir el préstamo aparecen arriba **Deuda pendiente**, **Próxima cuota** y
**Liquidar hoy por**. Al costado está el botón **Ir al préstamo**: abre el
detalle de ese préstamo, sin tener que buscarlo en la lista.

**Dos botones que ahorran tiempo:**

- **Cuota completa** — pone el monto exacto de la cuota, para no tipearlo
- **Liquidar préstamo** — el cliente quiere pagar todo hoy y cerrar

#### Abono a capital

Si el cliente trae **más** de lo que debe de la cuota, escribe en **Monto** todo
lo que entregó y en **Abono a capital** la parte que va a capital. Lo que hace
el abono depende del método del préstamo, y **la leyenda debajo del campo te lo
dice**:

| Método del préstamo | Qué hace el abono |
|---|---|
| Los de tabla fija (interés fijo, francés, interés primero y capital después) | Paga el capital de las **próximas cuotas** y les perdona el interés |
| **Abierto (solo interés)** | Baja la deuda y el interés de las cuotas que faltan |
| **Interés fijo primero, capital después (abierto)** | Baja la deuda y **recalcula las cuotas que faltan**, con el mismo plazo |
| **Préstamo abierto (interés mensual)** | Baja el capital, el interés de los meses que siguen y el capital que queda para el final |

En los abiertos a abonos, antes de registrar, abajo de *"Así se aplica el pago"*
el programa te dice cómo queda la próxima cuota: *"Con el abono, la cuota 8 pasa
de RD$ 192,857.14 a RD$ 108,333.33 (25,000.00 de interés)."* Léelo con el
cliente antes de apretar **Registrar pago**.

### 7.6. Contratos

El **archivo digital**: los papeles de cada préstamo guardados en la
computadora.

Cada fila tiene dos botones:

- **Archivos** — entra a los documentos de ese contrato. Ahí subes fotos de
  la cédula, el contrato firmado, lo que haga falta.
- **Pagaré** — vuelve a abrir el pagaré para verlo o imprimirlo otra vez.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 22 — Pantalla de Contratos con los botones          │
│     Archivos y Pagaré en las filas                             │
└────────────────────────────────────────────────────────────────┘
```

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 23 — Expediente de un contrato con archivos subidos │
└────────────────────────────────────────────────────────────────┘
```

#### Cómo sale el pagaré notarial

- **Lo que ves en la vista previa es exactamente lo que sale en el papel**: las
  mismas hojas, cortadas en el mismo lugar.
- **Las firmas van siempre juntas y desde la segunda hoja**, con el nombre de
  cada uno debajo de su raya. Nunca quedan partidas entre dos hojas.
- Después de la firma del notario dice **FIN DEL ACTO** y cuántas hojas tiene el
  acta: lo que alguien escriba debajo no forma parte del contrato.
- **Cada hoja lleva al pie** el nombre del negocio, el préstamo y el número de
  página (*Página 1 de 2*).
- Si el préstamo tiene cuotas que no miden lo mismo (el abierto o el de interés
  primero y capital después), el acta **no dice un monto por cuota**: remite al
  cuadro de pagos. Si es abierto a abonos, explica cómo se aplican los abonos.

---

### 7.7. Eliminar un préstamo

A veces hay que borrar un préstamo entero: se cargó de prueba, se registró dos
veces, o simplemente nunca existió. Para eso está el botón **Eliminar
préstamo**, abajo del todo en *Préstamos > (abrir el préstamo) > Editar*.

Solo lo ve quien tenga el permiso **Préstamos (eliminar)**, que se otorga en
*Usuarios > Permisos*. Pide un **motivo** obligatorio.

Qué pasa cuando eliminas:

- El préstamo **desaparece** del Panel, de los reportes, de la lista de
  préstamos y de la cartera del cliente. Los números bajan como si nunca se
  hubiera prestado.
- **El Historial lo sigue mostrando.** Ahí queda escrito quién lo eliminó,
  cuándo y por qué. Eso no se borra nunca.
- Queda **15 días en Reciclaje**, por si hay que devolverlo.

#### El comprobante fiscal (NCF)

Si el préstamo tiene comprobante, aparece una casilla: **"Liberar el
comprobante fiscal para poder usarlo otra vez"**.

Marcarla devuelve ese número a la fila, y la próxima factura lo va a usar en
vez de seguir de largo. Sirve para el caso típico: un empleado gastó un NCF en
un préstamo de prueba y ese número no se puede perder.

**Cuándo NO marcarla.** Si ese comprobante ya se le entregó a un cliente en un
recibo, o ya se reportó a la DGII, no lo liberes: quedarían dos documentos con
el mismo número, y eso sí se sanciona. Por eso la casilla **viene marcada sola
únicamente cuando el préstamo no tiene ningún cobro** — que es el único caso en
que se puede afirmar que ese papel nunca salió de la oficina. Si hubo cobros,
la casilla arranca apagada y el programa te explica por qué.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 47 — Recuadro de eliminar préstamo con la casilla   │
│     del comprobante fiscal y el aviso                          │
└────────────────────────────────────────────────────────────────┘
```

### 7.8. Reciclaje

La papelera. Está en el menú de la izquierda y guarda lo que se eliminó, en
tres gavetas: **Préstamos**, **Clientes** y **Contratos**.

Cada fila dice qué era, quién lo borró, por qué, y **cuántos días le quedan**.
Pasados los **15 días se borra solo y para siempre**.

Tres botones:

- **Ver detalle** — muestra todo lo que se sabe del registro eliminado.
- **Restaurar** — lo devuelve al sistema. Vuelve a aparecer en los listados,
  en el Panel y en los reportes.
- **Eliminar** — lo borra ya, sin esperar los 15 días. **Esto no se deshace**
  y no queda respaldo; lo único que sobrevive es la línea del Historial.

Ver la papelera pide el permiso **Reciclaje**. Restaurar y borrar piden además
**Préstamos (eliminar)**: mirar qué se borró y deshacerlo no son el mismo
poder.

> ⚠️ **Al restaurar un préstamo puede que no recupere su comprobante.** Si
> mientras estaba en la papelera se facturó y a esa factura le tocó ese número,
> el comprobante ya se emitió en otro documento y no se puede devolver. El
> préstamo se restaura **sin NCF** y el programa te lo avisa; hay que asignarle
> uno nuevo.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 48 — Reciclaje con las tres gavetas y la columna     │
│     de días restantes                                          │
└────────────────────────────────────────────────────────────────┘
```

---

## 8. DealControl — vehículos, ventas y alquileres

La oficina del dealer.

### 8.1. Panel

El resumen: cuántos vehículos tienes, cuántos vendidos, cuántos alquilados y
cuánta plata te deben.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 24 — Panel de DealControl completo                  │
└────────────────────────────────────────────────────────────────┘
```

### 8.2. Vehículos

El inventario. Cada vehículo tiene un **estado**:

| Estado | Qué significa |
|---|---|
| **Disponible** | Está en el lote, se puede vender o alquilar |
| **Reservado** | Alguien lo separó con un adelanto |
| **Vendido** | Ya se vendió |
| **Alquilado** | Está afuera, alquilado a un cliente |
| **Baja** | Ya no es parte del inventario |

**El estado lo maneja el programa solo.** Cuando vendes pasa a Vendido;
cuando el alquiler se cierra vuelve a Disponible. No hay que tocarlo a mano.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 25 — Lista de vehículos con los distintos estados   │
└────────────────────────────────────────────────────────────────┘
```

**Para agregar uno:** botón **Nuevo vehículo**. Carga marca, modelo, año,
color, chasis (VIN), placa y **matrícula**. Después lo que te costó y a
cuánto lo vas a vender.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 26 — Formulario de vehículo nuevo                   │
└────────────────────────────────────────────────────────────────┘
```

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 27 — Ficha de un vehículo con sus fotos y gastos    │
└────────────────────────────────────────────────────────────────┘
```

### 8.3. Importación / gastos

Acá se anota todo lo que gastaste en traer y preparar un vehículo: aduana,
flete, pintura, mecánica.

**Para qué sirve:** el programa suma esos gastos al costo del vehículo, así
sabes **cuánto ganaste de verdad** cuando lo vendas. Sin esto, la ganancia
que ves es mentira.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 28 — Pantalla de gastos de importación de un        │
│     vehículo, con varios gastos cargados                       │
└────────────────────────────────────────────────────────────────┘
```

### 8.4. Ventas al contado

El cliente paga todo de una vez y se lleva el vehículo. Eliges el vehículo,
el cliente, el precio y el método de pago. El vehículo pasa solo a
**Vendido**.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 29 — Pantalla de venta al contado                   │
└────────────────────────────────────────────────────────────────┘
```

### 8.5. Ventas financiadas

El cliente paga en **plazos**. Es la venta más común y la más delicada.

Al crearla pones:

- **Precio** del vehículo
- **Inicial** — cuánto deja hoy
- **Cantidad de plazos** y cada cuántos días
- **Fecha del primer plazo**

El programa arma el plan de pagos y lo muestra antes de guardar.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 30 — Nueva venta financiada con el plan de plazos   │
└────────────────────────────────────────────────────────────────┘
```

Después, cada vez que el cliente paga, entras al **detalle de la venta** y
registras el cobro. Ahí ves cuánto lleva pagado y cuánto falta.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 31 — Detalle de una venta financiada: plazos,       │
│     cobros y lo que falta                                      │
└────────────────────────────────────────────────────────────────┘
```

**Dos botones importantes:**

- **Editar** — corrige la venta si te equivocaste al cargarla. Puede incluso
  cambiar la cantidad de plazos: la plata ya cobrada se reparte sola en el
  plan nuevo y **los recibos ya entregados no cambian**.
- **Cancelar** — el cliente devolvió el vehículo y se deshace la venta.
  **Se apaga solo cuando la venta ya está saldada**: una venta cobrada por
  completo no se cancela.

### 8.6. Alquileres (rent a car)

Alquilar un vehículo por días.

Al crear el alquiler pones el vehículo, el cliente, **desde cuándo hasta
cuándo** y la **tarifa**. El programa calcula el total.

**La tarifa se puede poner por día o por mes.** Hay dos casillas y escribes la
que tengas a mano: al llenar una, **la otra se completa sola**. Un mes cuenta
como 30 días.

| Si escribes… | El programa pone… |
|---|---|
| Tarifa por día: `1,500` | Tarifa por mes: `45,000` |
| Tarifa por mes: `30,000` | Tarifa por día: `1,000` |

Sirve para cuando el trato se habla en meses ("se lo dejo en 30 mil al mes")
pero el contrato se cobra por días.

> 💡 El total siempre se calcula con la **tarifa por día**, que es la que queda
> guardada. La mensual es solo una comodidad para no sacar la cuenta a mano.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 32 — Pantalla de nuevo alquiler                     │
└────────────────────────────────────────────────────────────────┘
```

En el **detalle del alquiler** está todo lo demás:

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 33 — Detalle de un alquiler activo, con los botones │
│     Renovar, Editar y Cerrar arriba                            │
└────────────────────────────────────────────────────────────────┘
```

**Los tres botones:**

**🔵 Renovar** — el cliente sigue con el auto más días. Pones la fecha nueva y
la tarifa (la misma o una nueva). El vehículo **no** vuelve al inventario.

> 💡 Si le cambias la tarifa, **los días que ya usó siguen al precio viejo**.
> El precio nuevo rige de ahí en adelante. Es lo justo, y el programa lo hace
> solo.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 34 — Ventana de "Renovar alquiler" con la fecha     │
│     nueva y la tarifa                                          │
└────────────────────────────────────────────────────────────────┘
```

**⚪ Editar** — corrige errores de tipeo. Solo mientras el alquiler está
abierto y **solo si todavía no se renovó**.

**🔴 Cerrar alquiler** — el contrato termina. El programa pregunta **cuál de
las dos cosas pasó**:

| Opción | Cuándo se usa | Qué pasa con la plata |
|---|---|---|
| **Devuelto** | El cliente usó el auto y lo trajo | Es plata ganada. Si trajo tarde, se cobran los días de más |
| **Cancelado** | El alquiler no llegó a pasar | No es ingreso. Lo que cobraste queda a favor del cliente |

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 35 — Ventana de cierre preguntando Devuelto o       │
│     Cancelado                                                  │
└────────────────────────────────────────────────────────────────┘
```

En los dos casos el vehículo **vuelve a Disponible** solo.

**Si se pasó la fecha** y el auto no volvió, el detalle muestra un cartel
naranja con los días de atraso y la plata que corresponde de más. Ahí
decides: lo cierras o lo renuevas.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 36 — Cartel de alquiler atrasado                    │
└────────────────────────────────────────────────────────────────┘
```

**Los cobros del alquiler** se registran en la misma pantalla, más abajo. Un
alquiler normalmente se paga en dos veces: un adelanto al retirar y el resto
al devolver.

---

## 9. POS-500 — punto de venta

La oficina del mostrador.

### 9.1. Vender

**La pantalla del día a día.** Así se hace una venta:

1. **Pasa el producto por el lector de código de barras**, o escribe el
   código y aprieta Enter, o búscalo por nombre
2. Repite con todos los productos
3. Si hace falta, cambia la cantidad de alguna línea
4. Elige **cómo paga**: efectivo, tarjeta, transferencia o mixto
5. Si es efectivo, escribe **con cuánto paga** y el programa dice **el
   vuelto**
6. Aprieta **Cobrar**

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 37 — Pantalla de Vender con varios productos en el  │
│     carrito y el total abajo                                   │
└────────────────────────────────────────────────────────────────┘
```

La factura se **imprime sola**. El stock de cada producto **baja solo**.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 38 — Factura / ticket impreso                       │
└────────────────────────────────────────────────────────────────┘
```

> 💡 Si el negocio tiene activada la **comisión del vendedor**, al lado del
> subtotal ves cuánto vas ganando con esa venta.

### 9.2. Productos

El catálogo. Cada producto tiene código, nombre, **precio**, **cantidad en
stock** y, si aplica, **fecha de caducidad**.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 39 — Lista de productos                             │
└────────────────────────────────────────────────────────────────┘
```

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 40 — Formulario de producto nuevo                   │
└────────────────────────────────────────────────────────────────┘
```

### 9.3. Almacén

Para **entrar mercancía** cuando llega del suplidor, y para **corregir el
stock** cuando el conteo físico no coincide con lo que dice el programa.

Toda corrección pide un **motivo** (se rompió, se lo robaron, error de
conteo). Queda anotado en el historial: así después se sabe qué pasó.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 41 — Pantalla de Almacén con una entrada de         │
│     mercancía                                                  │
└────────────────────────────────────────────────────────────────┘
```

### 9.4. Caducidad

La lista de lo que **está por vencerse o ya se venció**. Míralo una vez por
semana: es plata que se pierde si no la sacas a tiempo.

El programa también puede **mandarte un correo** avisando. Se configura en
Configuración → Correo.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 42 — Pantalla de Caducidad con productos por vencer │
└────────────────────────────────────────────────────────────────┘
```

### 9.5. Buscar comprobante

Para encontrar una factura ya emitida: por número, por fecha o por cliente.
Desde acá se **reimprime** o se **anula**.

> ⚠️ Anular una factura **devuelve el stock** y deja el registro marcado como
> anulado. La factura **no se borra**: eso es ilegal.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 43 — Pantalla de Buscar comprobante                 │
└────────────────────────────────────────────────────────────────┘
```

### 9.6. Cuadre de caja

**Al final del día.** Muestra cuánto se vendió, cuántas facturas se hicieron
y cuánto debería haber en la caja.

Cuentas la plata física y la comparas con lo que dice el programa. Si sobra o
falta, ahí se ve.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 44 — Pantalla de Cuadre de caja                     │
└────────────────────────────────────────────────────────────────┘
```

---

## 10. Pantallas que están en los tres modos

### 10.1. Reportes

Informes con filtros de fecha. Se pueden **imprimir** o **guardar en PDF**.
Cada oficina tiene los suyos: préstamos y cobranza en PrestControl, ventas y
alquileres en DealControl, ventas y productos en POS-500.

### 10.2. Reporte al buró de crédito (Equifax)

El buró de crédito te pide, cada cierto tiempo, un archivo con **todos los
préstamos** y cómo viene pagando cada cliente. Esta pantalla lo arma sola.

Se abre desde **Reportes**, con el botón **«Buró de crédito»**.

**Cómo se usa, paso a paso:**

1. **Preparar reporte.** El programa recorre la cartera y te muestra cuántas
   cuentas salen y en qué condición está cada una: al día, en atraso, legal,
   castigado o saldado. Todavía no se generó ningún archivo.

2. **Mirar qué falta.** Abajo del resumen hay una lista de clientes con datos
   incompletos. Hay dos clases:
   - **Obligatorio** (la casilla tildada): sin eso el buró rechaza ese
     renglón. Son la cédula, el nombre y el tipo de préstamo.
   - El resto: el archivo sale igual, pero el reporte queda pobre. Conviene
     ir completándolos de a poco.

   Para completarlos vas a **Clientes**, abrís la ficha y desplegás
   **«Datos para el buró de crédito»**.

3. **Clasificar los préstamos.** En la grilla, la columna **Tipo de préstamo**
   se puede cambiar ahí mismo. El buró quiere saber para qué era la plata:

   | Opción | Cuándo va |
   |---|---|
   | Consumo (CON) | El préstamo común a una persona |
   | Hipotecario / vivienda (VIV) | Para comprar o arreglar una casa |
   | Comercial (COM) | A una empresa, para su negocio |
   | Microcrédito PYME (MIC) | A un negocio chico o un emprendedor |
   | Financiamiento de vehículo (FIV) | Para comprar un carro o una motor |

   Tildá **Reestr.** solo si ese préstamo es el refinanciamiento de otro
   anterior. Cuando termines, apretá **«Guardar clasificación»**.

4. **Generar el archivo para Equifax.** Te pregunta dónde guardarlo y arma el
   `.xlsx` con el formato exacto que pidió el buró. Ese archivo es el que se
   manda.

> ⚠️ Si todavía faltan datos obligatorios, el programa te avisa y te pregunta
> si querés el archivo igual. Pensalo: lo que se manda al buró le queda en el
> historial a esa persona durante años.

**Dos cosas que conviene saber:**

- Se reporta **una fila por préstamo**, no por cliente. Alguien con tres
  préstamos aparece tres veces, que es como lo quiere el buró.
- El programa **no inventa nada**. Lo que no esté cargado va vacío y te lo
  avisa antes.

### 10.3. Historial

**Todo lo que pasó en el programa, quién lo hizo y cuándo.** No se puede
borrar ni editar. Sirve para averiguar qué ocurrió: quién registró tal pago,
quién cambió tal precio.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 45 — Pantalla de Historial con varios movimientos   │
└────────────────────────────────────────────────────────────────┘
```

### 10.4. Usuarios

Solo el administrador la ve. Acá se crean las cuentas de los empleados y se
marca **qué puede hacer cada uno**: hay quien solo cobra, quien solo vende,
quien puede todo.

> 💡 **Consejo:** dale a cada empleado su propia cuenta. Si todos usan la
> misma, el historial no sirve para nada.

### 10.5. Configuración

| Sección | Para qué |
|---|---|
| **Apariencia** | Modo claro/oscuro, tamaño del texto |
| **Contraseña** | Cambiar la tuya |
| **Comprobante fiscal (NCF)** | La secuencia autorizada por la DGII |
| **Respaldo** | Copias de seguridad, manuales y automáticas |
| **Exportar a Excel** | Bajar toda la información a una planilla |
| **Correo** | Para los avisos automáticos — ver abajo |
| **ITBIS y comisión** *(solo POS-500)* | El impuesto y la comisión del vendedor |

**Sobre el comprobante fiscal (NCF):** cuando marcas la casilla **"Usar
secuencia local de comprobantes"**, los campos se **borran solos**. Es a
propósito: lo que estaba escrito era solo un ejemplo y no hay que usarlo.
Escribe ahí la secuencia que **la DGII le autorizó a tu negocio**.

> ⚠️ Cada oficina lleva **su propia** secuencia. Lo que configures en
> DealControl no afecta a PrestControl ni al POS-500.

**Sobre el correo automático:** la casilla no alcanza. Gmail exige una
**contraseña de aplicación** —un código de 16 letras que genera Google, distinto
de la contraseña de la cuenta— y para poder generarla la cuenta tiene que tener
la **verificación en 2 pasos** prendida.

Si al entrar a la página de contraseñas de aplicación Google contesta *"la
configuración que buscas no está disponible para tu cuenta"*, es exactamente
eso: falta prender la verificación en 2 pasos. El paso a paso completo está en
**`docs\CORREO-GMAIL.md`**, en la misma carpeta donde se instaló FAControl.

**Sobre exportar a Excel:** el archivo sale con el nombre de la oficina al
final (`FAControl_Export_2026-08-01 DealControl.xlsx`), así no se pisan entre
ellos si exportas las tres el mismo día.

---

## 11. Respaldos: no perder la información

> ### 🔴 Lo más importante de todo el manual
>
> Si la computadora se rompe, se moja o se la roban, **la información se va
> con ella**. El respaldo es lo único que la salva.

**Respaldo manual** — Configuración → Respaldo → **Respaldar ahora**. Eliges
dónde guardar el archivo. Hazlo **antes de cualquier cosa importante**.

**Respaldo automático** — en la misma pantalla se activa y se elige cada
cuántos días. Pon como carpeta destino la de **Google Drive**: así el
respaldo sube solo a internet y sobrevive aunque la computadora no.

Debajo de la casilla dice **cuándo fue el último respaldo automático**. Míralo
de vez en cuando.

#### Si el respaldo automático falla

El respaldo automático corre solo al abrir el programa. Si alguna vez no puede
hacerlo, aparece **un cartel amarillo** en esa misma pantalla con la fecha y el
motivo, y **no se va hasta que un respaldo salga bien**.

```
┌────────────────────────────────────────────────────────────────┐
│  📷 IMAGEN 46 — Configuración → Respaldo, con el cartel        │
│     amarillo de respaldo automático fallido                    │
└────────────────────────────────────────────────────────────────┘
```

Si lo ves: **haz un respaldo a mano con el botón de arriba** y avisa. Los
motivos más comunes son que la carpeta de destino ya no existe (se borró la de
Google Drive) o que el disco se llenó.

> 🔴 **Por qué importa tanto:** antes este error no se veía en ningún lado. El
> respaldo podía estar fallando meses y en la pantalla se seguía leyendo la
> fecha del último respaldo **bueno**, que se confunde con "todavía no toca".
> Uno se enteraba el día que necesitaba el respaldo, que es el peor día.

**Restaurar** — el botón está al lado. Eliges el archivo de respaldo y el
programa vuelve a como estaba ese día.

> ⚠️ **Restaurar reemplaza todo lo actual.** Lo que hiciste después de ese
> respaldo se pierde. Usalo solo si de verdad hace falta.

---

## 12. Si algo sale mal

| Lo que ves | Qué hacer |
|---|---|
| **"No se pudo conectar con MySQL"** | El motor de la base de datos está apagado. Reinicia la computadora. Si sigue igual: tecla Windows → escribe `services.msc` → busca **MySQL80** → clic derecho → **Iniciar** |
| **"MySQL rechazó el usuario o la contraseña"** | La contraseña de MySQL no coincide con la configurada. Llama al desarrollador |
| **Un botón del menú no aparece** | No tienes permiso para esa pantalla. Pídeselo al administrador |
| **La impresora no imprime** | Revisa que esté encendida, con papel y elegida en Configuración |
| **El lector de código no funciona** | Prueba en el Bloc de notas: si ahí tampoco escribe, es el lector, no el programa |
| **Me olvidé la contraseña** | El administrador la puede cambiar desde Usuarios. Si el que la olvidó es el administrador, llama al desarrollador |
| **El programa se cerró solo** | Vuelve a abrirlo: no se pierde nada, todo se guarda al momento. Si pasa seguido, avisa |

**Antes de llamar, ten a mano:**

1. **Qué estabas haciendo** exactamente cuando pasó
2. **Una foto del mensaje de error** (con el celular alcanza)
3. La carpeta `logs`, que está donde se instaló el programa

**Soporte:** Yuber Santana — **849-438-0242**

Si tienes **AnyDesk** instalado (viene con el instalador), ábrelo y pasa el
número que muestra: con eso se puede entrar a la computadora a distancia y
resolverlo sin moverse de donde estás.

---

## 13. Palabras que vas a leer seguido

| Palabra | Qué quiere decir |
|---|---|
| **Cuota** | Cada uno de los pagos en que se divide un préstamo |
| **Plazo** | Lo mismo que cuota, pero en las ventas de vehículos |
| **Mora** | Una cuota que lleva más de 15 días sin pagarse |
| **Capital** | La plata que prestaste, sin contar el interés |
| **Saldar** | Terminar de pagar todo |
| **NCF** | Número de Comprobante Fiscal: la numeración que autoriza la DGII |
| **ITBIS** | El impuesto de las ventas (18% en República Dominicana) |
| **Cuadre** | Contar la plata de la caja y compararla con lo que dice el sistema |
| **Expediente** | La carpeta digital con los papeles de un cliente o contrato |
| **Anular** | Dejar sin efecto una factura, sin borrarla |

---

*FAControl · Familia Almonte Auto Import SRL · Desarrollado por Yuber Santana*
