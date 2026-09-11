-- =============================================================
-- FAControl — Los permisos de Reciclaje, visibles en Usuarios > Permisos
-- Script: 047_permisos_reciclaje.sql
--
-- Pedido del cliente (2026-09-10): "hay que agregar en Usuarios > Permisos la
-- de ver Reciclaje y también otro para restaurar y eliminar".
--
-- EL BUG QUE DESTAPA ESTE PEDIDO
-- ------------------------------
-- La 046 creó `reciclaje` y `prestamos_eliminar` y se los dio a Admin y
-- Programador. Pero el catálogo de checkboxes de Usuarios > Permisos se arma
-- así (UsuarioRepository.ObtenerCatalogoPermisosDeModoAsync):
--
--     JOIN rol r ON r.id = rp.rol_id
--     WHERE r.modo = @modo
--
-- o sea, lista SOLO los permisos que otorga algún rol DE ESA ESTANCIA. Admin y
-- Programador son globales (`modo IS NULL`), así que esos dos permisos nunca
-- entraban al catálogo: existían en la base, funcionaban, y no había forma de
-- marcárselos a nadie desde la pantalla.
--
-- POR QUÉ NO SE ARREGLA DÁNDOSELOS A UN ROL
-- -----------------------------------------
-- La salida fácil era otorgárselos al Supervisor de prestcontrol. Pero eso los
-- REGALA: todo Supervisor podría borrar para siempre sin que nadie lo decida.
-- El cliente pidió poder darlos, no darlos por defecto.
--
-- LA SOLUCIÓN: `permiso_modo`
-- ---------------------------
-- Una tabla que declara "este permiso pertenece al catálogo de esta estancia",
-- independiente de qué rol lo otorgue. El catálogo pasa a ser la unión de:
--   · lo que otorgan los roles de la estancia (como hasta ahora), y
--   · lo que esta tabla declara.
--
-- Con la tabla vacía el comportamiento es idéntico al de antes, así que no
-- toca nada existente. Y un permiso puede estar en DOS catálogos, que es justo
-- lo que hace falta: los préstamos viven en PrestControl y en AutoControl.
--
-- TRES PERMISOS Y NO UNO
-- ----------------------
-- Mirar la papelera, deshacer un borrado y rematar un registro para siempre
-- son tres poderes distintos, y el tercero no tiene vuelta atrás.
--
-- MIGRACION para bases existentes; las nuevas reciben lo mismo desde 001.
-- Idempotente.
-- =============================================================
SET NAMES utf8mb4;

-- -------------------------------------------------------------
-- 1. La tabla que declara a qué catálogo pertenece cada permiso
-- -------------------------------------------------------------
CREATE TABLE IF NOT EXISTS permiso_modo (
  permiso_id INT UNSIGNED NOT NULL,
  modo       ENUM('prestcontrol','dealercontrol','autocontrol','pos500') NOT NULL,
  PRIMARY KEY (permiso_id, modo),
  CONSTRAINT fk_permiso_modo_permiso FOREIGN KEY (permiso_id)
    REFERENCES permiso (id) ON DELETE CASCADE
) ENGINE=InnoDB;

-- -------------------------------------------------------------
-- 2. Los dos permisos nuevos
--    `reciclaje` (ver) ya existe desde 046.
-- -------------------------------------------------------------
INSERT INTO permiso (codigo, nombre, descripcion)
SELECT 'reciclaje_restaurar', 'Reciclaje (restaurar)',
       'Devolver al sistema un préstamo, cliente o contrato eliminado'
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM permiso WHERE codigo='reciclaje_restaurar');

INSERT INTO permiso (codigo, nombre, descripcion)
SELECT 'reciclaje_eliminar', 'Reciclaje (borrar para siempre)',
       'Borrado permanente e irreversible desde la papelera. No queda respaldo'
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM permiso WHERE codigo='reciclaje_eliminar');

-- -------------------------------------------------------------
-- 3. Al catálogo de las dos estancias donde hay préstamos
--    DealControl y POS-500 no tienen papelera: sus datos son otros.
-- -------------------------------------------------------------
INSERT IGNORE INTO permiso_modo (permiso_id, modo)
SELECT p.id, m.modo
FROM permiso p
CROSS JOIN (SELECT 'prestcontrol' AS modo UNION ALL SELECT 'autocontrol') m
WHERE p.codigo IN ('prestamos_eliminar','reciclaje','reciclaje_restaurar','reciclaje_eliminar');

-- -------------------------------------------------------------
-- 4. Admin y Programador los reciben, como todo lo demás.
--    Ningún rol de estancia los recibe: se otorgan uno por uno.
-- -------------------------------------------------------------
INSERT IGNORE INTO rol_permiso (rol_id, permiso_id)
SELECT r.id, p.id FROM rol r CROSS JOIN permiso p
WHERE r.nombre IN ('Admin','Programador') AND r.modo IS NULL
  AND p.codigo IN ('reciclaje_restaurar','reciclaje_eliminar');

-- Las cuentas que YA existen no pasan por el trigger (solo corre al insertar o
-- al cambiar de rol), asi que sin esto los Admin de hoy no verian los botones.
INSERT IGNORE INTO usuario_permiso (usuario_id, permiso_id)
SELECT u.id, p.id
FROM usuario u
JOIN rol r ON r.id = u.rol_id AND r.nombre IN ('Admin','Programador') AND r.modo IS NULL
CROSS JOIN permiso p
WHERE p.codigo IN ('reciclaje_restaurar','reciclaje_eliminar');
