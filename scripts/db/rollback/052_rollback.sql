-- =============================================================
-- FAControl — Rollback de 052_anular_cobro.sql
-- Script: 052_rollback.sql
--
-- Deshace la migración 052: quita la FK/columna pago.cobro_id, borra la tabla
-- cobro y el permiso cobros_anular. Idempotente.
--
-- ⚠ ADVERTENCIA: borrar la tabla `cobro` elimina los snapshots guardados; los
-- cobros ya registrados dejarían de poder anularse por snapshot. Correr solo en
-- desarrollo o si se revierte la función por completo.
-- =============================================================
SET NAMES utf8mb4;
USE facontrol_db;

-- FK de pago.cobro_id
SET @existe := (SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS
  WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'pago' AND CONSTRAINT_NAME = 'fk_pago_cobro');
SET @sql := IF(@existe = 1,
  "ALTER TABLE pago DROP FOREIGN KEY fk_pago_cobro",
  'SELECT "fk_pago_cobro no existe"');
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

-- Índice ix_pago_cobro
SET @existe := (SELECT COUNT(*) FROM information_schema.STATISTICS
  WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'pago' AND INDEX_NAME = 'ix_pago_cobro');
SET @sql := IF(@existe = 1,
  "ALTER TABLE pago DROP KEY ix_pago_cobro",
  'SELECT "ix_pago_cobro no existe"');
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

-- Columna pago.cobro_id
SET @existe := (SELECT COUNT(*) FROM information_schema.COLUMNS
  WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'pago' AND COLUMN_NAME = 'cobro_id');
SET @sql := IF(@existe = 1,
  "ALTER TABLE pago DROP COLUMN cobro_id",
  'SELECT "pago.cobro_id no existe"');
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

-- Tabla cobro
DROP TABLE IF EXISTS cobro;

-- Permiso cobros_anular (permiso_modo y rol_permiso/usuario_permiso caen por FK ON DELETE CASCADE)
DELETE FROM permiso WHERE codigo = 'cobros_anular';
