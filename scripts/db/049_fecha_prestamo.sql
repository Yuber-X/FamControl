-- =============================================================
-- FAControl — Fecha en que se entrego el dinero
-- Script: 049_fecha_prestamo.sql
--
-- Pedido del cliente (2026-09-17, Veronica): en el pagare del metodo
-- "Sistema frances abierto" no van las cuotas —ese prestamo es abierto y el
-- cliente abona cuando quiere—, sino el total a pagar y LA FECHA EN QUE SE
-- PRODUJO EL PRESTAMO.
--
-- POR QUE UNA COLUMNA NUEVA
-- La tabla ya tenia tres fechas y ninguna sirve para esto:
--   fecha_inicio  es la del PRIMER PAGO (casi nunca el dia del desembolso)
--   fecha_acto    es la del acto notarial, que puede firmarse despues
--   created_at    es cuando se cargo en FAControl; en un prestamo viejo que se
--                 carga hoy diria 2026 aunque el dinero se entrego en 2024
--
-- Es NULL-able a proposito: los prestamos que ya existen no tienen ese dato y
-- no se puede inventar. El pagare, cuando falta, cae a la fecha del primer pago.
--
-- La usa tambien Importar prestamos, que ya leia "Fecha del prestamo" de los
-- documentos del cliente y hasta ahora la descartaba.
--
-- Idempotente: la aplica MigradorEsquema al arrancar y puede repetirse.
-- =============================================================
SET NAMES utf8mb4;
USE facontrol_db;

SET @tiene_fecha := (SELECT COUNT(*) FROM information_schema.COLUMNS
  WHERE TABLE_SCHEMA = DATABASE()
    AND TABLE_NAME = 'prestamo'
    AND COLUMN_NAME = 'fecha_prestamo');

SET @sql := IF(@tiene_fecha = 0,
  "ALTER TABLE prestamo
     ADD COLUMN fecha_prestamo DATE NULL AFTER fecha_inicio",
  'SELECT "prestamo.fecha_prestamo ya existe"');
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

SELECT COLUMN_NAME, IS_NULLABLE, DATA_TYPE
FROM information_schema.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'prestamo'
  AND COLUMN_NAME = 'fecha_prestamo';
