-- =============================================================
-- FAControl — Fecha limite del prestamo abierto
-- Script: 050_prestamo_abierto_fecha_limite.sql
--
-- Pedido del cliente (2026-09-17, Marleni por WhatsApp): el pagare abierto
-- puede tener o NO tener fecha limite. Mando una imagen de un interruptor
-- ON/OFF con un campo "Fecha:" debajo para explicarlo.
--
-- COMO SE GUARDA
--   plazo_cuotas      sigue siendo el plazo interno (36 o 48 meses): es lo que
--                     arma los vencimientos con los que se cobra el interes.
--   tiene_fecha_limite  1 = esos meses son un PLAZO PACTADO y el pagare y el
--                     acta lo dicen; 0 = el prestamo es abierto sin fecha y el
--                     plazo es solo una proyeccion interna.
--
-- La FECHA en si no se guarda: es el vencimiento de la ultima cuota, que ya
-- esta en la tabla `cuota`. Guardarla aparte seria un segundo lugar donde la
-- misma fecha puede quedar distinta.
--
-- Los prestamos que ya existen quedan en 0 (sin fecha limite), que es lo que
-- eran: los abiertos se creaban sin plazo pactado y los demas metodos no usan
-- esta columna.
--
-- Idempotente: la aplica MigradorEsquema al arrancar y puede repetirse.
-- =============================================================
SET NAMES utf8mb4;
USE facontrol_db;

SET @tiene_col := (SELECT COUNT(*) FROM information_schema.COLUMNS
  WHERE TABLE_SCHEMA = DATABASE()
    AND TABLE_NAME = 'prestamo'
    AND COLUMN_NAME = 'tiene_fecha_limite');

SET @sql := IF(@tiene_col = 0,
  "ALTER TABLE prestamo
     ADD COLUMN tiene_fecha_limite TINYINT(1) NOT NULL DEFAULT 0 AFTER fecha_prestamo",
  'SELECT "prestamo.tiene_fecha_limite ya existe"');
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

SELECT COLUMN_NAME, COLUMN_DEFAULT, IS_NULLABLE
FROM information_schema.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'prestamo'
  AND COLUMN_NAME = 'tiene_fecha_limite';
