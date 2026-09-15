{ =============================================================
  FAControl — ¿Hace falta instalar el runtime de Visual C++ x64?

  Se incluye DENTRO de [Code] en los dos .iss. Lo usan las líneas de
  comun_payload.iss que copian y corren vc_redist.x64.exe.

  Microsoft deja la versión instalada en el registro de 64 bits. Se pide
  14.40 o más nuevo (Visual Studio 2022): con uno más viejo las DLL de
  Tesseract pueden no cargar. Instalar el nuevo encima de uno viejo es
  seguro: el redistribuible se actualiza solo y no rompe otros programas.
  ============================================================= }

function FaltaRuntimeVC(): Boolean;
var
  Instalado, Menor: Cardinal;
  Clave: String;
begin
  Clave := 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64';
  Result := True;
  if RegQueryDWordValue(HKLM64, Clave, 'Installed', Instalado) and (Instalado = 1) and
     RegQueryDWordValue(HKLM64, Clave, 'Minor', Menor) and (Menor >= 40) then
    Result := False;
end;
