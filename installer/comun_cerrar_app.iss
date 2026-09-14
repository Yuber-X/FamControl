{ =============================================================
  FAControl — Cerrar la aplicación antes de reemplazar sus archivos
  (lo usan el INSTALADOR y el ACTUALIZADOR)

  SOLO CÓDIGO PASCAL: se incluye DENTRO de la sección [Code] de cada .iss.
  No poner acá secciones [Setup] ni [Files].

  POR QUÉ (pedido del cliente 2026-09-14: "que el actualizador cierre el
  software, el punto es que sea anti-tontos")

  Hasta la 2.3.0 se usaba AppMutex: Inno veía FAControl abierto y le PEDÍA al
  usuario que lo cerrara, con Reintentar / Cancelar. Ahí es donde la gente se
  equivoca: aprieta Reintentar sin cerrar nada, o cierra la ventana pero no la
  que quedó detrás de un diálogo, o cancela creyendo que actualizó. El 2026-09-05
  una actualización "terminó" con la app abierta y no cambió nada.

  AHORA el propio instalador lo cierra:
    1. Avisa una sola vez (lo que no esté guardado se pierde).
    2. Pide cerrarlo por las buenas (taskkill sin /F = como apretar la X).
    3. Si en unos segundos sigue abierto (un diálogo modal no deja cerrar),
       lo fuerza.
    4. Confirma con el mutex que ya no queda ninguno antes de copiar.

  FORZAR NO ARRIESGA DATOS. Cada cobro, préstamo o venta es UNA transacción de
  MySQL: si el proceso muere a la mitad, MySQL deshace lo que no llegó a
  confirmarse. Lo único que se pierde es un formulario sin guardar, y por eso
  el aviso del paso 1.
  ============================================================= }

function FAControlAbierto(): Boolean;
begin
  { El mismo mutex que levanta la app al arrancar (App.NombreMutex). Lo ve
    aunque FAControl esté abierto en OTRA sesión de Windows. }
  Result := CheckForMutexes('{#AppMutexNombre}');
end;

function EsperarQueCierre(Segundos: Integer): Boolean;
var
  Intento: Integer;
begin
  for Intento := 1 to Segundos * 4 do
  begin
    if not FAControlAbierto() then
    begin
      Result := True;
      Exit;
    end;
    Sleep(250);
  end;
  Result := not FAControlAbierto();
end;

procedure TerminarFAControl(Forzar: Boolean);
var
  Argumentos: String;
  Codigo: Integer;
begin
  Argumentos := '/IM {#AppExe} /T';
  if Forzar then
    Argumentos := '/F ' + Argumentos;
  { Si no hay proceso, taskkill devuelve error y no pasa nada: se ignora. }
  Exec(ExpandConstant('{sys}\taskkill.exe'), Argumentos, '', SW_HIDE,
       ewWaitUntilTerminated, Codigo);
end;

{ Devuelve '' si FAControl quedó cerrado (o no estaba abierto). Si no, el
  motivo, que Inno muestra en la página "Preparando la instalación". }
function CerrarFAControl(Accion: String): String;
begin
  Result := '';
  if not FAControlAbierto() then
    Exit;

  if not WizardSilent() then
    if MsgBox('FAControl está abierto en esta computadora y se va a cerrar solo para ' +
              Accion + '.' + #13#10 + #13#10 +
              'Si alguien está a mitad de un cobro o de un formulario, termínelo antes de ' +
              'continuar: lo que no esté guardado se pierde. Lo ya guardado no corre ningún riesgo.' + #13#10 + #13#10 +
              '¿Cerrar FAControl y continuar?',
              mbConfirmation, MB_OKCANCEL) <> IDOK then
    begin
      Result := 'Se canceló porque FAControl sigue abierto. Vuelva a ejecutar este archivo ' +
                'cuando se pueda cerrar el programa.';
      Exit;
    end;

  TerminarFAControl(False);
  if EsperarQueCierre(8) then
    Exit;

  TerminarFAControl(True);
  if EsperarQueCierre(10) then
    Exit;

  Result := 'No se pudo cerrar FAControl. Reinicie la computadora y vuelva a ejecutar ' +
            'este archivo antes de abrir el programa. Si vuelve a pasar, llame al soporte: ' +
            '{#AppTelefono}.';
end;

{ Justo antes de copiar. Va acá y no al abrir el asistente: entre la primera
  pantalla y "Instalar" alguien puede volver a abrir FAControl. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := CerrarFAControl('actualizarlo');
end;

{ Desinstalar con la app abierta dejaría archivos bloqueados en la carpeta. }
function InitializeUninstall(): Boolean;
var
  Motivo: String;
begin
  Motivo := CerrarFAControl('desinstalarlo');
  Result := Motivo = '';
  if not Result then
    MsgBox(Motivo, mbError, MB_OK);
end;
