-- =============================================================
-- FAControl — Anular un cobro (con snapshot para reverso exacto)
-- Script: 052_anular_cobro.sql
--
-- PEDIDO DE LA CLIENTA (Veronica Nuñez, 2026-12-17, vía Jean Carlo):
--   "agregar un espacio donde se pueda anular el pago por si se va un número mal
--    o un cero de más en el registro del cobro... anular un registro de pago o
--    editar... eliminar pago."
--
-- POR QUÉ UN SNAPSHOT Y NO "recalcular hacia atrás"
-- ------------------------------------------------
-- Registrar un cobro (PagoService.RegistrarPagoAsync) es path-dependent: aplica
-- a varias cuotas, REPROGRAMA las que faltan en los métodos abiertos, RECALCULA
-- el interés sobre el capital rebajado y puede SALDAR el préstamo. Revertir eso
-- recalculando es frágil. En su lugar, al cobrar se guarda un SNAPSHOT del estado
-- previo (cuotas + estado del préstamo) y, al anular, se RESTAURA ese snapshot
-- tal cual. Reverso exacto y auditable.
--
-- NCF (DGII): al anular, el comprobante del cobro queda MARCADO como anulado y
-- NO se reutiliza (regla DGII). El cobro correcto que se registre después toma el
-- siguiente NCF de la secuencia.
--
-- MIGRACION para bases existentes; las nuevas reciben lo mismo desde 001.
-- Idempotente.
-- =============================================================
SET NAMES utf8mb4;
USE facontrol_db;

-- -------------------------------------------------------------
-- 1. Tabla cobro: agrupa los `pago` de un mismo cobro y guarda el snapshot
--    del estado previo (para el reverso exacto al anular).
-- -------------------------------------------------------------
CREATE TABLE IF NOT EXISTS cobro (
  id              BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  prestamo_id     BIGINT UNSIGNED NOT NULL,
  fecha_pago      DATETIME      NOT NULL,                 -- UTC
  metodo_pago     ENUM('efectivo','transferencia','cheque','otro') NOT NULL DEFAULT 'efectivo',
  monto_total     DECIMAL(15,2) NOT NULL,
  ncf             VARCHAR(19)   NULL,                     -- comprobante del cobro (si lo lleva)
  estado          ENUM('activo','anulado') NOT NULL DEFAULT 'activo',
  snapshot        JSON          NOT NULL,                 -- estado previo de cuotas + préstamo
  notas           TEXT          NULL,
  created_by      BIGINT UNSIGNED NULL,                   -- quién cobró
  created_at      DATETIME      NOT NULL DEFAULT (UTC_TIMESTAMP()),
  anulado_at      DATETIME      NULL,
  anulado_por     BIGINT UNSIGNED NULL,                   -- quién anuló
  anulado_motivo  VARCHAR(250)  NULL,
  PRIMARY KEY (id),
  KEY ix_cobro_prestamo (prestamo_id),
  KEY ix_cobro_estado (estado),
  CONSTRAINT fk_cobro_prestamo FOREIGN KEY (prestamo_id)
    REFERENCES prestamo (id) ON DELETE RESTRICT,
  CONSTRAINT fk_cobro_usuario FOREIGN KEY (created_by)
    REFERENCES usuario (id) ON DELETE SET NULL,
  CONSTRAINT fk_cobro_anulador FOREIGN KEY (anulado_por)
    REFERENCES usuario (id) ON DELETE SET NULL
) ENGINE=InnoDB;

-- -------------------------------------------------------------
-- 2. pago.cobro_id: liga cada pago a su cobro.
--    NULL en los pagos anteriores a esta migración (no se pueden anular con
--    snapshot; para esos sigue valiendo el contra-asiento del diseño original).
-- -------------------------------------------------------------
SET @existe := (SELECT COUNT(*) FROM information_schema.COLUMNS
  WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'pago' AND COLUMN_NAME = 'cobro_id');
SET @sql := IF(@existe = 0,
  "ALTER TABLE pago
     ADD COLUMN cobro_id BIGINT UNSIGNED NULL
     COMMENT 'Cobro al que pertenece (052). NULL = pago anterior a la migración.'
     AFTER id",
  'SELECT "pago.cobro_id ya existe"');
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

-- Índice de pago.cobro_id
SET @existe := (SELECT COUNT(*) FROM information_schema.STATISTICS
  WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'pago' AND INDEX_NAME = 'ix_pago_cobro');
SET @sql := IF(@existe = 0,
  "ALTER TABLE pago ADD KEY ix_pago_cobro (cobro_id)",
  'SELECT "ix_pago_cobro ya existe"');
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

-- FK de pago.cobro_id -> cobro.id
SET @existe := (SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS
  WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'pago' AND CONSTRAINT_NAME = 'fk_pago_cobro');
SET @sql := IF(@existe = 0,
  "ALTER TABLE pago ADD CONSTRAINT fk_pago_cobro
     FOREIGN KEY (cobro_id) REFERENCES cobro (id) ON DELETE SET NULL",
  'SELECT "fk_pago_cobro ya existe"');
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

-- -------------------------------------------------------------
-- 3. Permiso para anular un cobro. Sensible: por defecto SOLO Admin y
--    Programador (globales). Entra al catálogo de PrestControl y AutoControl
--    (permiso_modo, 047) para poder otorgarlo uno por uno a Supervisor/Cobrador.
-- -------------------------------------------------------------
INSERT INTO permiso (codigo, nombre, descripcion)
SELECT 'cobros_anular', 'Cobros (anular)',
       'Anular un cobro mal registrado (revierte las cuotas y el préstamo; queda en auditoría)'
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM permiso WHERE codigo='cobros_anular');

INSERT IGNORE INTO permiso_modo (permiso_id, modo)
SELECT p.id, m.modo
FROM permiso p
CROSS JOIN (SELECT 'prestcontrol' AS modo UNION ALL SELECT 'autocontrol') m
WHERE p.codigo = 'cobros_anular';

INSERT IGNORE INTO rol_permiso (rol_id, permiso_id)
SELECT r.id, p.id FROM rol r CROSS JOIN permiso p
WHERE r.nombre IN ('Admin','Programador') AND r.modo IS NULL
  AND p.codigo = 'cobros_anular';

-- Las cuentas Admin/Programador que YA existen no pasan por el trigger.
INSERT IGNORE INTO usuario_permiso (usuario_id, permiso_id)
SELECT u.id, p.id
FROM usuario u
JOIN rol r ON r.id = u.rol_id AND r.nombre IN ('Admin','Programador') AND r.modo IS NULL
CROSS JOIN permiso p
WHERE p.codigo = 'cobros_anular';
