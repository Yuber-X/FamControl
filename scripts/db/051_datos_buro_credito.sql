-- =============================================================
-- FAControl — Datos para el reporte al buro de credito (Equifax)
-- Script: 051_datos_buro_credito.sql
--
-- PEDIDO DEL CLIENTE (2026-10-23, dos documentos en el Active):
--   "ESTRUCTURA PARA REPORTAR A CLIENTES (PRODUCTO PRESTAMO).xlsx"
--   "INSTRUCTIVO PARA COMPLETAR DATA DE PRESTAMOS-V2.pdf"
-- Son la plantilla y el instructivo que Equifax
-- (recoleccion.informacion@equifax.com) le exige a la financiera para
-- REPORTAR su cartera al buro. FAControl tiene que GENERAR ese archivo:
-- no es un formato de entrada.
--
-- QUE FALTABA
-- La estructura pide 50 columnas. De los 21 campos de cliente, la tabla
-- solo tenia 5 (nombre, apellido, cedula, direccion, telefono). Los demas
-- no existian en ningun lado, asi que no habia de donde sacarlos.
--
-- POR QUE TODO NULL-ABLE (decision Yuber, 2026-11-29)
-- La financiera ya tiene cartera cargada. Hacerlos obligatorios trabaria el
-- alta de prestamos hasta que alguien complete 16 campos de cada cliente
-- viejo. Entran como opcionales y el generador del reporte avisa que
-- cliente esta incompleto ANTES de exportar, para irlos llenando sin
-- frenar la operacion.
--
-- tipo_entidad es la excepcion: entra NOT NULL con 'P' (persona fisica)
-- porque es lo que es toda la cartera actual, y dejarlo nulo obligaria a
-- tocar 100% de las fichas para decir lo obvio.
--
-- MONEDA: se guarda en ISO 4217 (DOP/USD) como manda CLAUDE.md 8.1, y el
-- generador la traduce a "RD$"/"US$", que es como la quiere Equifax.
--
-- Idempotente: la aplica MigradorEsquema al arrancar y puede repetirse.
-- =============================================================
SET NAMES utf8mb4;
USE facontrol_db;

-- GROUP_CONCAT corta en 1024 bytes por defecto y aca se arma un ALTER
-- bastante mas largo que eso.
SET SESSION group_concat_max_len = 16384;

-- -------------------------------------------------------------
-- cliente: datos personales, demograficos y laborales del buro
-- -------------------------------------------------------------
SET @faltan_cliente := (
  SELECT GROUP_CONCAT(CONCAT('ADD COLUMN ', d.definicion) ORDER BY d.orden SEPARATOR ', ')
  FROM (
              SELECT 1  AS orden, 'tipo_entidad'     AS col, "tipo_entidad ENUM('P','E') NOT NULL DEFAULT 'P' COMMENT 'P=persona fisica, E=empresa (RNC)'" AS definicion
    UNION ALL SELECT 2,  'sexo',              "sexo ENUM('M','F') NULL"
    UNION ALL SELECT 3,  'estado_civil',      "estado_civil ENUM('S','C','U','D') NULL COMMENT 'Soltero/Casado/Union libre/Divorciado'"
    UNION ALL SELECT 4,  'ocupacion',         "ocupacion VARCHAR(100) NULL"
    UNION ALL SELECT 5,  'fecha_nacimiento',  "fecha_nacimiento DATE NULL"
    UNION ALL SELECT 6,  'nacionalidad',      "nacionalidad VARCHAR(60) NULL"
    UNION ALL SELECT 7,  'sector',            "sector VARCHAR(120) NULL"
    UNION ALL SELECT 8,  'calle_numero',      "calle_numero VARCHAR(120) NULL"
    UNION ALL SELECT 9,  'municipio',         "municipio VARCHAR(100) NULL"
    UNION ALL SELECT 10, 'ciudad',            "ciudad VARCHAR(100) NULL"
    UNION ALL SELECT 11, 'provincia',         "provincia VARCHAR(100) NULL"
    UNION ALL SELECT 12, 'pais',              "pais VARCHAR(60) NULL"
    UNION ALL SELECT 13, 'telefono2',         "telefono2 VARCHAR(20) NULL"
    UNION ALL SELECT 14, 'empresa_trabajo',   "empresa_trabajo VARCHAR(150) NULL"
    UNION ALL SELECT 15, 'moneda_salario',    "moneda_salario CHAR(3) NULL COMMENT 'ISO 4217: DOP o USD'"
    UNION ALL SELECT 16, 'salario_mensual',   "salario_mensual DECIMAL(18,2) NULL"
  ) d
  WHERE NOT EXISTS (
    SELECT 1 FROM information_schema.COLUMNS c
    WHERE c.TABLE_SCHEMA = DATABASE()
      AND c.TABLE_NAME   = 'cliente'
      AND c.COLUMN_NAME  = d.col)
);

SET @sql := IF(@faltan_cliente IS NULL,
  'SELECT "cliente: las columnas del buro ya existen"',
  CONCAT('ALTER TABLE cliente ', @faltan_cliente));
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

-- -------------------------------------------------------------
-- prestamo: clasificacion que pide el buro
--
-- tipo_buro: CON=Consumo, VIV=Hipotecario/Vivienda, COM=Comercial,
--            MIC=Microcredito (PYME), FIV=Financiamiento de vehiculos.
-- Va NULL-able: no se puede adivinar la finalidad de un prestamo viejo.
-- El generador avisa cual falta. AutoControl si se puede proponer solo
-- como FIV, pero eso lo decide la capa de servicio, no la base.
--
-- reestructurado: el instructivo (pag. 7) pide reportar un prestamo
-- refinanciado como "REESTRUCTURADO <TIPO>" para no perder la trazabilidad
-- con el credito original.
-- -------------------------------------------------------------
SET @faltan_prestamo := (
  SELECT GROUP_CONCAT(CONCAT('ADD COLUMN ', d.definicion) ORDER BY d.orden SEPARATOR ', ')
  FROM (
              SELECT 1 AS orden, 'tipo_buro'      AS col, "tipo_buro ENUM('CON','VIV','COM','MIC','FIV') NULL COMMENT 'Clasificacion del instructivo de Equifax'" AS definicion
    UNION ALL SELECT 2, 'reestructurado', "reestructurado TINYINT(1) NOT NULL DEFAULT 0 COMMENT '1 = refinanciado; se reporta como REESTRUCTURADO <TIPO>'"
  ) d
  WHERE NOT EXISTS (
    SELECT 1 FROM information_schema.COLUMNS c
    WHERE c.TABLE_SCHEMA = DATABASE()
      AND c.TABLE_NAME   = 'prestamo'
      AND c.COLUMN_NAME  = d.col)
);

SET @sql := IF(@faltan_prestamo IS NULL,
  'SELECT "prestamo: las columnas del buro ya existen"',
  CONCAT('ALTER TABLE prestamo ', @faltan_prestamo));
PREPARE s FROM @sql; EXECUTE s; DEALLOCATE PREPARE s;

-- -------------------------------------------------------------
-- Relleno automatico desde el pagare notarial (044)
--
-- El prestamo YA venia guardando sexo, nacionalidad, estado civil y
-- ocupacion del deudor, porque el acta esta declinada en genero y sin eso
-- sale mal escrita. Son datos del mismo cliente, cargados por la misma
-- persona: sirven para no obligar a Veronica a tipear cuatro campos por
-- cada cliente que ya tiene un pagare firmado.
--
-- Reglas:
--   - Solo donde el campo del cliente esta NULL. Nunca pisa lo cargado.
--   - Por cada campo se toma el prestamo MAS RECIENTE que lo tenga, no el
--     mas reciente a secas: un acta vieja con el dato vale mas que una
--     nueva que lo dejo en blanco.
--   - deudor_sexo 0 es "no indicado" y se descarta.
--   - El estado civil del acta es texto libre; se mapea por su inicial a
--     las cuatro opciones del buro. "Viudo" no existe en la estructura de
--     Equifax, asi que queda NULL para que lo resuelva una persona.
--
-- OJO: el acta es una FOTO del momento de firmar. Si el deudor se caso
-- despues, el acta sigue diciendo "soltero" a proposito. Por eso esto es
-- un punto de partida editable, no una verdad: el generador del reporte
-- muestra que cliente quedo incompleto o dudoso antes de exportar.
-- -------------------------------------------------------------
UPDATE cliente c
SET
  c.sexo = COALESCE(c.sexo, (
    SELECT CASE p.deudor_sexo WHEN 1 THEN 'M' WHEN 2 THEN 'F' END
    FROM prestamo p
    WHERE p.cliente_id = c.id AND p.deleted_at IS NULL AND p.deudor_sexo IN (1, 2)
    ORDER BY p.created_at DESC, p.id DESC LIMIT 1)),

  c.nacionalidad = COALESCE(c.nacionalidad, (
    SELECT TRIM(p.deudor_nacionalidad)
    FROM prestamo p
    WHERE p.cliente_id = c.id AND p.deleted_at IS NULL
      AND TRIM(COALESCE(p.deudor_nacionalidad, '')) <> ''
    ORDER BY p.created_at DESC, p.id DESC LIMIT 1)),

  c.ocupacion = COALESCE(c.ocupacion, (
    SELECT TRIM(p.deudor_ocupacion)
    FROM prestamo p
    WHERE p.cliente_id = c.id AND p.deleted_at IS NULL
      AND TRIM(COALESCE(p.deudor_ocupacion, '')) <> ''
    ORDER BY p.created_at DESC, p.id DESC LIMIT 1)),

  c.estado_civil = COALESCE(c.estado_civil, (
    SELECT CASE UPPER(LEFT(TRIM(p.deudor_estado_civil), 1))
             WHEN 'S' THEN 'S'   -- Soltero/a
             WHEN 'C' THEN 'C'   -- Casado/a
             WHEN 'U' THEN 'U'   -- Union libre
             WHEN 'D' THEN 'D'   -- Divorciado/a
           END
    FROM prestamo p
    WHERE p.cliente_id = c.id AND p.deleted_at IS NULL
      AND UPPER(LEFT(TRIM(COALESCE(p.deudor_estado_civil, '')), 1)) IN ('S', 'C', 'U', 'D')
    ORDER BY p.created_at DESC, p.id DESC LIMIT 1))
WHERE c.deleted_at IS NULL
  AND (c.sexo IS NULL OR c.nacionalidad IS NULL
       OR c.ocupacion IS NULL OR c.estado_civil IS NULL);

-- Cuanto quedo completo tras el relleno
SELECT
  COUNT(*)                                                AS clientes_activos,
  SUM(sexo IS NOT NULL)                                   AS con_sexo,
  SUM(estado_civil IS NOT NULL)                           AS con_estado_civil,
  SUM(ocupacion IS NOT NULL)                              AS con_ocupacion,
  SUM(nacionalidad IS NOT NULL)                           AS con_nacionalidad
FROM cliente
WHERE deleted_at IS NULL;

-- -------------------------------------------------------------
-- Verificacion
-- -------------------------------------------------------------
SELECT TABLE_NAME, COLUMN_NAME, COLUMN_TYPE, IS_NULLABLE
FROM information_schema.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND ( (TABLE_NAME = 'cliente' AND COLUMN_NAME IN
          ('tipo_entidad','sexo','estado_civil','ocupacion','fecha_nacimiento',
           'nacionalidad','sector','calle_numero','municipio','ciudad','provincia',
           'pais','telefono2','empresa_trabajo','moneda_salario','salario_mensual'))
     OR (TABLE_NAME = 'prestamo' AND COLUMN_NAME IN ('tipo_buro','reestructurado')) )
ORDER BY TABLE_NAME, ORDINAL_POSITION;
