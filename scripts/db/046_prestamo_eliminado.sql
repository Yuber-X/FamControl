-- =============================================================
-- FAControl — Eliminar un préstamo y devolver su NCF a la bolsa
-- Script: 046_prestamo_eliminado.sql
--
-- Pedido del cliente (2026-09-10): "el empleado usó un NCF en un préstamo de
-- prueba, se quiere eliminar el préstamo y que el NCF pueda volver a usarse
-- como corresponde". Y: que el préstamo eliminado desaparezca de Panel y
-- Reportes "como si nunca se hubiera prestado", pero que Historial siga
-- mostrando todo lo que hicieron los usuarios.
--
-- POR QUÉ NO SE BORRA DE VERDAD
-- -----------------------------
-- Un DELETE real se llevaría por delante las cuotas, los pagos y los recibos
-- ya impresos, y dejaría la auditoría apuntando a un id que no existe. Acá se
-- marca `deleted_at` y TODA consulta de negocio lo filtra; Historial es la
-- única pantalla que no filtra, a propósito.
--
-- EL NCF ES LO DELICADO
-- ---------------------
-- Reusar un comprobante que ya se le entregó a un cliente, o que ya se
-- reportó en el 607, es sancionable: quedarían dos documentos con el mismo
-- número. Reusar uno que nunca salió de la oficina es legítimo, porque nunca
-- se emitió. El sistema NO puede distinguir los dos casos, así que no lo
-- adivina: al eliminar, el Admin decide con una casilla, y queda escrito en
-- Historial quién liberó qué. La casilla viene marcada sola únicamente cuando
-- el préstamo no tiene ni un cobro — el único caso en que se puede afirmar
-- que ningún papel salió con ese número.
--
-- Ojo: desde 041 los COBROS también consumen NCF. Un préstamo con cobros
-- puede liberar varios comprobantes de una vez, no uno.
--
-- Y OJO CON LAS CLAVES ÚNICAS. `uq_prestamo_ncf` y `uq_pago_ncf` impiden que
-- dos filas lleven el mismo comprobante. Por eso liberar NO es solo copiar el
-- número a la bolsa: hay que dejar en NULL el `ncf` de la fila eliminada, o la
-- próxima venta choca contra la clave única al intentar reusarlo. El número no
-- se pierde — queda en `ncf_liberado` y escrito en la descripción de auditoría,
-- que es donde Historial lo lee.
--
-- CÓMO VUELVE A USARSE
-- --------------------
-- Los liberados van a `ncf_liberado`. Al reservar el siguiente NCF se toma
-- primero el más bajo disponible de esa bolsa y solo después se avanza
-- `ncf_secuencia.proxima`. Así se rellena el hueco en vez de dejarlo, que es
-- justo lo que la DGII espera de un rango autorizado.
--
-- MIGRACION para bases existentes; las nuevas reciben lo mismo desde 001.
-- Idempotente.
-- =============================================================
SET NAMES utf8mb4;

-- -------------------------------------------------------------
-- 1. Borrado lógico del préstamo
--    deleted_motivo no es adorno: es lo que se lee en Reciclaje y en
--    Historial para saber por qué desapareció una cartera de RD$ 300,000.
-- -------------------------------------------------------------
SET @existe := (SELECT COUNT(*) FROM information_schema.COLUMNS
  WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='prestamo' AND COLUMN_NAME='deleted_at');
SET @sql := IF(@existe=0,
  "ALTER TABLE prestamo
     ADD COLUMN deleted_at     DATETIME        NULL AFTER updated_at,
     ADD COLUMN deleted_by     BIGINT UNSIGNED NULL AFTER deleted_at,
     ADD COLUMN deleted_motivo VARCHAR(250)    NULL AFTER deleted_by",
  'SELECT "prestamo.deleted_at ya existe"');
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

-- El índice lleva deleted_at PRIMERO porque la consulta que más corre es
-- "los que NO están eliminados", no "los eliminados".
SET @existe := (SELECT COUNT(*) FROM information_schema.STATISTICS
  WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='prestamo' AND INDEX_NAME='ix_prestamo_deleted');
SET @sql := IF(@existe=0,
  "ALTER TABLE prestamo ADD KEY ix_prestamo_deleted (deleted_at, id)",
  'SELECT "ix_prestamo_deleted ya existe"');
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

-- -------------------------------------------------------------
-- 2. La bolsa de comprobantes liberados
--    UNIQUE sobre ncf: un mismo comprobante no se puede liberar dos veces,
--    ni aunque alguien elimine, restaure y vuelva a eliminar.
--    usado_at NULL = disponible. No se borra la fila al usarlo: se deja el
--    rastro de que ese número se emitió dos veces y cuándo.
-- -------------------------------------------------------------
CREATE TABLE IF NOT EXISTS ncf_liberado (
  id             BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  modo           ENUM('prestcontrol','dealercontrol','autocontrol','pos500') NOT NULL,
  prefijo        VARCHAR(5)      NOT NULL,
  numero         BIGINT UNSIGNED NOT NULL,
  largo          TINYINT UNSIGNED NOT NULL,
  ncf            VARCHAR(19)     NOT NULL,
  origen_entidad ENUM('prestamo','pago') NOT NULL,
  origen_id      BIGINT UNSIGNED NULL,
  liberado_at    DATETIME        NOT NULL DEFAULT (UTC_TIMESTAMP()),
  liberado_por   BIGINT UNSIGNED NULL,
  usado_at       DATETIME        NULL,
  PRIMARY KEY (id),
  UNIQUE KEY uq_ncf_liberado_ncf (ncf),
  KEY ix_ncf_liberado_disponible (modo, prefijo, usado_at, numero),
  CONSTRAINT fk_ncf_liberado_usuario FOREIGN KEY (liberado_por)
    REFERENCES usuario (id) ON DELETE SET NULL
) ENGINE=InnoDB;

-- -------------------------------------------------------------
-- 3. Permisos nuevos
--    Dos y no uno: MIRAR la papelera y BORRAR no son el mismo poder.
-- -------------------------------------------------------------
INSERT INTO permiso (codigo, nombre, descripcion)
SELECT 'prestamos_eliminar', 'Préstamos (eliminar)',
       'Eliminar un préstamo por completo y, si corresponde, liberar su NCF'
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM permiso WHERE codigo='prestamos_eliminar');

INSERT INTO permiso (codigo, nombre, descripcion)
SELECT 'reciclaje', 'Reciclaje',
       'Ver los préstamos, clientes y contratos eliminados'
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM permiso WHERE codigo='reciclaje');

-- Admin y Programador los reciben; ningún otro rol, ni siquiera Supervisor.
INSERT IGNORE INTO rol_permiso (rol_id, permiso_id)
SELECT r.id, p.id FROM rol r CROSS JOIN permiso p
WHERE r.nombre IN ('Admin','Programador') AND r.modo IS NULL
  AND p.codigo IN ('prestamos_eliminar','reciclaje');

-- Las cuentas que YA existen no pasan por el trigger (solo corre al insertar
-- o al cambiar de rol), así que sin esto los Admin de hoy no verían el botón.
INSERT IGNORE INTO usuario_permiso (usuario_id, permiso_id)
SELECT u.id, p.id
FROM usuario u
JOIN rol r ON r.id = u.rol_id AND r.nombre IN ('Admin','Programador') AND r.modo IS NULL
CROSS JOIN permiso p
WHERE p.codigo IN ('prestamos_eliminar','reciclaje');
