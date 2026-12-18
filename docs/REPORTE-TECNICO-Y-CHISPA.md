# Reporte al Técnico + Asistente (Chispa) — FAControl (update 2026-12-18)

Replica en FAControl de las 4 features que se hicieron en POS-500. Para el
técnico y como referencia de lo que se agregó.

## 1. Reportar al Técnico (Configuración)

- Sección nueva en **Configuración → "Reportar al Técnico 🛠️"** (Configuración
  es exclusiva de Admin).
- Un **textarea** + dos **desplegables en cascada**: pantalla → sección
  (catálogo curado en `FAControl.Common/CatalogoPantallas.cs`, cubre los módulos
  de la suite: préstamos, dealer, autos, POS).
- Al pulsar **"📨 Reportar al Técnico"**:
  1. Guarda el reporte en la tabla `reporte_bug` (historial, inmutable).
  2. Genera **dos .md** en `…\LocalAppData\FAControl\reportes\`:
     `reporte-actual_*.md` (lo del cliente, **resaltado como lo principal**) y
     `historial-completo_*.md` (historial + **metadatos del software**).
  3. **Envía por correo automáticamente** al técnico
     (`AjustesLocales.CorreoDesarrollador`, o `CorreoTecnicoPorDefecto` =
     `yubersantanalizardo@gmail.com`) con los dos .md adjuntos.
  4. **Fallback** sin correo: guarda los .md y abre **WhatsApp** al técnico.

Piezas: `ReporteBugService`, `ReporteBugRepository`, `MetadatosSoftwareService`,
`EmailService.EnviarAsync(..., adjuntos)`, `CatalogoPantallas`, modelo
`ReporteBug` / `OrigenReporte`. (Convive con el `IncidenteService`/WhatsApp del
chat, que es un camino aparte más simple.)

## 2. Apartado oculto del Programador

- Página **`Pagina.Programador`** en el shell, gateada **estrictamente** por
  `SesionActual.EsProgramador` (ojo: en FAControl un Programador ES admin, así
  que NO se puede usar `EsAdmin` — un Admin común no debe verlo).
- Muestra el **historial de bugs de todo el software** (DataGrid) y el botón
  **"📤 Enviar Historial de Bugs"** (`OrigenReporte.Programador`).
- `ProgramadorViewModel` + `ProgramadorView`. La cuenta oculta es **`Yub`**
  (sembrada en 001/020), sin backdoor de contraseña.

## 3. Asistente (Chispa)

- **El mismo botón flotante abre y cierra** (ya existía `AlternarCommand`).
- **Carita NEUTRA 😐 en reposo** (default del `PersonajeControl`).
- Estados nuevos en `EstadoAsistente`: `Pensando`, `Feliz`, `Asombrado`,
  `Riendo`, `Triste` (+ los previos). El `PersonajeControl` (placeholder emoji
  con VisualStates) muestra un emoji por estado — el pixel-art de fase 2 los
  reemplaza sin tocar la lógica.
- **Triste solo al agotar tokens** (`AsistenteClaudeService.TokensAgotados`) y
  **persiste** hasta reponerlos (`AjustarEstadoReposo`).
- **Animación de evolución** la **primera vez** que se abre con la inteligencia
  activa (flag `AjustesLocales.EvolucionInteligenciaMostrada`, se reinicia al
  activar/quitar la inteligencia en Configuración).

## 4. Guion offline del asistente

Temas nuevos en `guion-es-do.json`: `reportar-tecnico`, `abrir-cerrar-chispa`,
`chispa-reacciones`, `aumentar-inteligencia` (26 temas en total).

## 5. Base de datos

- Tabla `reporte_bug` en `001_create_schema.sql` (instalaciones nuevas) y como
  **migración embebida `053_reporte_bug.sql`** (corre sola vía `MigradorEsquema`
  en bases existentes, idempotente). Rollback en `scripts/db/rollback/053_rollback.sql`.
- **Versión:** 2.8.0 (sin bump todavía — decisión de Yuber; el update.exe no se
  genera hasta su visto bueno).
