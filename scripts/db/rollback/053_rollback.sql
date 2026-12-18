-- Rollback de 053_reporte_bug.sql
-- OJO: va en scripts/db/rollback/ (NO en scripts/db/) para que el glob 0*.sql
-- del embebido NO lo tome como migración y lo ejecute.
USE facontrol_db;

DROP TABLE IF EXISTS reporte_bug;
