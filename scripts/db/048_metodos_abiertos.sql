-- =============================================================
-- FAControl — Metodos abiertos a abonos a capital
-- Script: 048_metodos_abiertos.sql
--
-- Pedido del cliente (2026-09-11, Marleni):
--   "Ahi pasa con muchos clientes que trae hasta 500,000 mil pesos necesito
--    que reste al capital y reduzca interes para pagar el siguiente mes"
--
-- DOS METODOS NUEVOS (reglas confirmadas por Yuber el 2026-09-13):
--
--   capital_diferido_abierto  Interes fijo primero, capital despues. Un abono
--                             baja el saldo y las cuotas que faltan se
--                             reprograman con el MISMO PLAZO: la cuota baja.
--
--   frances_abierto           Meses de solo interes y despues cuota francesa
--                             fija. Un abono baja el saldo y se conserva la
--                             MISMA CUOTA: el prestamo termina antes y las
--                             cuotas que sobran quedan 'cancelada' en cero.
--
-- POR QUE METODOS NUEVOS Y NO CAMBIAR LOS QUE EXISTEN
-- En frances, cuota fija y capital diferido la tabla se pacta completa al
-- firmar (decision de Yuber del 2026-08-27). Cambiarles lo que hace un abono
-- reescribiria contratos que ya estan firmados. Los prestamos que ya existen
-- no cambian en nada.
--
-- cuota_inicio_capital (040) ahora tambien se usa en estos dos metodos.
--
-- Idempotente: la aplica MigradorEsquema al arrancar y puede repetirse.
-- =============================================================
SET NAMES utf8mb4;
USE facontrol_db;

SET @tiene_metodos := (SELECT COUNT(*) FROM information_schema.COLUMNS
  WHERE TABLE_SCHEMA = DATABASE()
    AND TABLE_NAME = 'prestamo'
    AND COLUMN_NAME = 'metodo_amortizacion'
    AND COLUMN_TYPE LIKE '%frances_abierto%');

SET @sql := IF(@tiene_metodos = 0,
  "ALTER TABLE prestamo MODIFY COLUMN metodo_amortizacion
     ENUM('frances','cuota_fija','solo_interes','capital_diferido',
          'capital_diferido_abierto','frances_abierto')
     NOT NULL DEFAULT 'cuota_fija'",
  'SELECT "metodo_amortizacion ya admite los metodos abiertos"');
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

SELECT COLUMN_NAME, COLUMN_TYPE
FROM information_schema.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'prestamo'
  AND COLUMN_NAME = 'metodo_amortizacion';
