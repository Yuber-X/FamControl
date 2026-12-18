-- =============================================================
-- FAControl — Reporte de bugs / cambios al técnico
-- Script: 053_reporte_bug.sql
--
-- PEDIDO DEL CLIENTE (2026-12-18):
--   "un botón 'Reportar al Técnico'... guardar y acumular un historial de bugs
--    y los metadatos de todo el software... y un apartado oculto (solo
--    programadores) con el historial y el botón 'Enviar Historial de Bugs'."
--
-- QUÉ GUARDA
-- ----------
-- Un historial acumulado e INMUTABLE de reportes: lo que escribió el cliente
-- desde Configuración (origen 'cliente') y lo que envía el programador desde el
-- apartado oculto (origen 'programador'). Nunca se borra una fila: es la
-- bitácora de soporte del software. El envío por correo con los .md adjuntos lo
-- hace la app (ReporteBugService); aquí solo vive el dato.
--
-- MIGRACION para bases existentes; las nuevas reciben lo mismo desde 001.
-- Idempotente (CREATE TABLE IF NOT EXISTS).
-- =============================================================
SET NAMES utf8mb4;
USE facontrol_db;

CREATE TABLE IF NOT EXISTS reporte_bug (
  id             BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  fecha_utc      DATETIME        NOT NULL,
  usuario_id     BIGINT UNSIGNED NULL,
  usuario_nombre VARCHAR(120)    NULL,
  rol            VARCHAR(60)     NULL,
  origen         ENUM('cliente','programador') NOT NULL DEFAULT 'cliente',
  pantalla       VARCHAR(80)     NULL,
  seccion        VARCHAR(120)    NULL,
  descripcion    TEXT            NOT NULL,
  app_version    VARCHAR(20)     NULL,
  metadatos      MEDIUMTEXT      NULL,
  enviado        TINYINT(1)      NOT NULL DEFAULT 0,
  created_at     TIMESTAMP       NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (id),
  KEY ix_reporte_fecha (fecha_utc),
  CONSTRAINT fk_reporte_usuario FOREIGN KEY (usuario_id)
    REFERENCES usuario (id) ON DELETE SET NULL
) ENGINE=InnoDB;
