using System.IO;
using System.Threading;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using FAControl.Common;
using FAControl.Data;
using FAControl.Services;
using FAControl.ViewModels;
using FAControl.Views;
using Serilog;

namespace FAControl.App;

/// <summary>
/// Bootstrap: Serilog + contenedor de dependencias + flujo login → shell.
/// ShutdownMode es OnExplicitShutdown porque cerramos la LoginWindow
/// antes de abrir el MainWindow.
/// </summary>
public partial class App : Application
{
    private ServiceProvider? _servicios;

    /// <summary>
    /// Nombre del mutex que marca "FAControl está corriendo". Lo levanta la
    /// aplicación y lo BUSCA el instalador (AppMutex en los .iss).
    ///
    /// POR QUÉ EXISTE (2026-09-05). La actualización 2.1.0 se instaló en la PC
    /// del cliente y la aplicación siguió igual que antes. La causa: la app
    /// estaba abierta, sus DLL estaban bloqueados y Windows no los pudo
    /// reemplazar. Inno traía CloseApplications, que se apoya en el Restart
    /// Manager, pero ese mecanismo no siempre alcanza —no ve procesos de otra
    /// sesión cuando el instalador se eleva con otra cuenta, y a una ventana
    /// modal abierta no la cierra— y entonces DIFIERE los archivos bloqueados
    /// al próximo reinicio de Windows. El asistente igual dice "terminó", el
    /// usuario nunca reinicia, y la actualización queda en el limbo.
    ///
    /// Con el mutex declarado, Inno detecta la aplicación abierta ANTES de
    /// copiar nada y pide cerrarla. Deja de ser un fallo silencioso.
    ///
    /// El nombre lleva "Global\" para que se vea entre sesiones de Windows:
    /// en la PC del mostrador puede haber más de un usuario con sesión iniciada.
    /// Si alguna vez cambia, hay que cambiarlo TAMBIÉN en los dos .iss.
    /// </summary>
    internal const string NombreMutex = @"Global\FAControl.App.Instancia";

    /// <summary>
    /// Se mantiene vivo mientras corre la aplicación. Es un campo y no una
    /// variable local a propósito: si el recolector lo liberara, el instalador
    /// dejaría de ver la aplicación abierta.
    /// </summary>
    private static Mutex? _mutex;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        TomarElMutex();
        ConfigurarSerilog();
        ConfigurarRedDeSeguridad();
        _servicios = ConfigurarServicios();

        // El tema ya NO es global: depende del MODO elegido (DealControl arranca
        // en modo noche). Se aplica en CicloDeVidaAsync apenas se elige el modo,
        // antes del login de esa estancia, para que no parpadee.

        Log.Information("FAControl iniciando");

        // Sin base de datos operativa no se muestra ninguna ventana:
        // diagnóstico con mensajes claros (y creación automática si falta)
        if (!await PrepararBaseDatosAsync())
        {
            Shutdown();
            return;
        }

        // El ciclo de vida se maneja a mano: nada de OnMainWindowClose, porque
        // las ventanas van y vienen (launcher → login → shell → launcher...).
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        await CicloDeVidaAsync();
    }

    /// <summary>
    /// Levanta el mutex que le avisa al instalador que la aplicación está
    /// abierta. NUNCA impide arrancar: si el mutex no se puede crear (permisos
    /// raros de la PC), la aplicación sigue su curso. Perder la señal es un
    /// problema del día que se actualiza; no poder trabajar, uno de todos los días.
    /// </summary>
    private static void TomarElMutex()
    {
        try
        {
            _mutex = new Mutex(initiallyOwned: false, NombreMutex);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "No se pudo crear el mutex de instancia; el instalador " +
                            "no va a poder detectar la aplicación abierta");
        }
    }

    /// <summary>
    /// Red de seguridad: cualquier error que nadie haya atrapado se registra y
    /// se le muestra al usuario, en vez de cerrar la aplicación de golpe.
    ///
    /// Existe porque pasó: un error al subir un archivo al expediente cerraba
    /// FAControl sin dejar rastro, y en la máquina del cliente eso es
    /// indistinguible de "el programa se rompió". Perder una pantalla es
    /// molesto; perder la aplicación entera sin explicación, mucho peor.
    /// </summary>
    private void ConfigurarRedDeSeguridad()
    {
        DispatcherUnhandledException += (_, e) =>
        {
            Log.Error(e.Exception, "Error no controlado en la interfaz");
            // El asistente deja constancia del problema para poder reportarlo.
            IncidenteService.CapturarExcepcion("(error inesperado)",
                "Error no controlado en la interfaz", e.Exception);
            MessageBox.Show(
                "Ocurrió un error inesperado.\n\n" + e.Exception.Message +
                "\n\nLa aplicación sigue abierta. Si se repite, avisa al soporte: " +
                Soporte.Telefono,
                "FAControl", MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Handled = true;   // no se cierra la app
        };

        // Tareas en segundo plano cuyo error nadie observó: se registran, pero
        // no se le avisa al usuario — no interrumpen nada que él esté haciendo.
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error(e.Exception, "Error no observado en una tarea en segundo plano");
            e.SetObserved();
        };
    }

    /// <summary>
    /// Ciclo completo pedido por Yuber (2026-07-17):
    ///   launcher → (elegir modo) → login → shell
    ///   shell "cerrar sesión"   → vuelve al LAUNCHER
    ///   shell "cambiar usuario" → vuelve al LOGIN del mismo modo
    ///   cerrar el launcher      → cierra la aplicación
    /// </summary>
    private async Task CicloDeVidaAsync()
    {
        // Arranque directo (cliente 2026-07-29): si el usuario marcó "abrir
        // siempre este modo", la primera vuelta se salta el launcher. Solo la
        // PRIMERA: al cerrar sesión vuelve a verlo, para poder cambiar de
        // estancia sin tener que entrar a Configuración.
        var directo = _servicios!.GetRequiredService<AjustesLocales>().ArranqueDirecto;
        // …salvo que la licencia no habilite ESE modo: ahí hace falta el
        // launcher para poder digitar el código que corresponda.
        if (directo is { } fijado
            && !_servicios!.GetRequiredService<LicenciaService>().PermiteModo(fijado))
            directo = null;

        while (true)
        {
            ModoApp? modo;
            if (directo is { } modoDirecto)
            {
                modo = modoDirecto;
                directo = null;
                Log.Information("Arranque directo en {Modo} (el usuario lo dejó fijado)", modoDirecto);
            }
            else
            {
                modo = MostrarLauncher();
            }

            if (modo is null)
                break;                       // cerró el launcher → se acaba la app

            // El tema de la estancia elegida (DealControl arranca oscuro) se
            // aplica ya: así el login de ese modo aparece con su tema, sin flicker.
            Tema.Aplicar(_servicios!.GetRequiredService<AjustesLocales>().TemaOscuroDe(modo.Value));

            // Se queda en el login de ESTE modo hasta que entre o cancele.
            // "Cambiar usuario" vuelve aquí sin pasar por el launcher.
            var volverAlLauncher = false;
            while (!volverAlLauncher)
            {
                if (!MostrarLogin(modo.Value))
                    break;                   // canceló el login → vuelve al launcher

                volverAlLauncher = await AbrirShellAsync(modo.Value);
            }
        }

        Shutdown();
    }

    /// <summary>Devuelve el modo elegido, o null si el usuario cerró el launcher.</summary>
    private ModoApp? MostrarLauncher()
    {
        var launcher = _servicios!.GetRequiredService<LauncherWindow>();
        MainWindow = launcher;
        return launcher.ShowDialog() == true ? launcher.ModoElegido : null;
    }

    /// <summary>True si el login fue exitoso; false si se canceló.</summary>
    private bool MostrarLogin(ModoApp modo)
    {
        var login = _servicios!.GetRequiredService<LoginWindow>();
        // El VM se toma de la ventana, NO del contenedor: ambos son transient,
        // así que pedirlo aparte devolvería OTRA instancia y nos suscribiríamos
        // a un LoginExitoso que nunca se dispara.
        var loginVm = (LoginViewModel)login.DataContext;
        loginVm.Modo = modo;   // decide qué acceso se exige (puerta por modo)
        login.MostrarModo(IdentidadModo.De(modo));
        MainWindow = login;

        var entro = false;
        loginVm.LoginExitoso += (_, _) =>
        {
            entro = true;
            login.DialogResult = true;
        };
        login.ShowDialog();
        return entro;
    }

    /// <summary>
    /// Abre el shell y espera a que se cierre.
    /// True  = hay que volver al launcher (cerrar sesión).
    /// False = hay que volver al login del mismo modo (cambiar usuario).
    /// </summary>
    private async Task<bool> AbrirShellAsync(ModoApp modo)
    {
        var servicios = _servicios!;
        var shell = servicios.GetRequiredService<MainWindow>();
        var ajustes = servicios.GetRequiredService<AjustesLocales>();
        var mainVm = servicios.GetRequiredService<MainViewModel>();

        // El shell es nuevo pero el VM es el mismo: hay que reajustarlo al
        // usuario y al MODO activos (ambos cambian qué muestra el sidebar).
        mainVm.EstablecerModo(modo);

        shell.AplicarEscala(ajustes.FactorEscala);
        shell.MostrarModo(IdentidadModo.De(modo));

        // El punto de venta engancha su impresión la primera vez que se entra
        // (POS-500, 2026-07-30). Sus tablas ya están en la base de la suite.
        if (modo == ModoApp.Pos500)
            PrepararPuntoDeVenta();

        var configuracionVm = servicios.GetRequiredService<ConfiguracionViewModel>();
        configuracionVm.EscalaCambiada += shell.AplicarEscala;
        configuracionVm.TemaCambiado += Tema.Aplicar;

        // Abrir URLs externas (WhatsApp del técnico) del reporte al técnico y del
        // apartado del programador, igual que lo hace el panel del asistente.
        Action<string> abrirConSistema = url =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { Serilog.Log.Warning(ex, "No se pudo abrir la URL de envío {Url}", url); }
        };
        configuracionVm.AbrirUrlSolicitado = abrirConSistema;
        servicios.GetRequiredService<ProgramadorViewModel>().AbrirUrlSolicitado = abrirConSistema;

        MainWindow = shell;
        shell.Show();
        await mainVm.InicializarAsync();

        // Papelera: borra lo que ya cumplió sus 15 días (046). Va acá y no en
        // el arranque porque cada baja se audita, y la auditoría exige una
        // sesión abierta. Nunca propaga, así que no puede frenar el shell.
        _ = servicios.GetRequiredService<ReciclajeService>().PurgarVencidosAsync();

        // Export automático a Excel (si está activo y toca) — en segundo plano
        _ = servicios.GetRequiredService<ExportacionService>().EjecutarAutomaticoSiTocaAsync(ajustes);
        // Respaldo automático de la BD (si está activo y toca) — en segundo plano
        _ = servicios.GetRequiredService<RespaldoService>().EjecutarAutomaticoSiTocaAsync(ajustes);
        // Correo automático (si está activo y toca) — en segundo plano. QUÉ se
        // manda depende de la estancia: en el punto de venta, el aviso de
        // mercancía por caducar al dueño; en las demás, los recordatorios de
        // cuota a los clientes. Pedido del cliente 2026-07-30.
        _ = SesionActual.Modo == ModoApp.Pos500
            ? servicios.GetRequiredService<FAControl.Services.Pos.RecordatorioCaducidadService>()
                .EjecutarAutomaticoSiTocaAsync()
            : servicios.GetRequiredService<RecordatorioService>().EjecutarAutomaticoSiTocaAsync();
        // Aviso de clientes pasados de fecha
        servicios.GetRequiredService<NotificadorVencidos>().Iniciar();

        // Espera a que el shell se cierre sin bloquear el hilo de UI
        var cerrado = new TaskCompletionSource<bool>();
        shell.Closed += (_, _) => cerrado.TrySetResult(shell.VolverAlLauncher);
        var volverAlLauncher = await cerrado.Task;

        // Se desuscribe: el shell muere aquí y dejarlo enganchado al VM singleton
        // haría que Configuración escale una ventana ya cerrada.
        configuracionVm.EscalaCambiada -= shell.AplicarEscala;
        configuracionVm.TemaCambiado -= Tema.Aplicar;

        return volverAlLauncher;
    }

    /// <summary>
    /// Diagnóstico previo al login. Los MessageBox van directo aquí (bootstrap,
    /// capa UI, aún no hay ventanas): IDialogService es para los ViewModels.
    /// Devuelve false cuando la app no debe continuar.
    /// </summary>
    private async Task<bool> PrepararBaseDatosAsync()
    {
        const string titulo = "FAControl";
        try
        {
            var verificador = _servicios!.GetRequiredService<VerificadorBaseDatos>();
            switch (await verificador.VerificarAsync())
            {
                case EstadoBaseDatos.Lista:
                    // La base existe pero puede venir de una versión anterior:
                    // aquí se le agregan las columnas/valores que trae esta.
                    return await PonerBaseAlDiaAsync(titulo);

                case EstadoBaseDatos.FaltaBaseDatos:
                    var crear = MessageBox.Show(
                        "La base de datos de FAControl todavía no existe en este equipo.\n\n" +
                        "¿Quieres crearla ahora? Toma solo unos segundos y no afecta nada más del sistema.",
                        titulo + " — Primer arranque",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
                    if (!crear)
                        return false;

                    await verificador.CrearEsquemaAsync();
                    Log.Information("Base de datos creada automáticamente en el primer arranque");
                    MessageBox.Show(
                        "Base de datos creada correctamente. ¡Todo listo para empezar!",
                        titulo, MessageBoxButton.OK, MessageBoxImage.Information);
                    return true;

                case EstadoBaseDatos.CredencialesInvalidas:
                    MessageBox.Show(
                        "MySQL rechazó el usuario o la contraseña configurados.\n\n" +
                        "Abre el archivo FAControl.App.dll.config que está en la carpeta " +
                        "de instalación (por defecto C:\\Program Files\\FAControl) con el " +
                        "Bloc de notas EJECUTADO COMO ADMINISTRADOR, y pon después de " +
                        "\"Pwd=\" la contraseña de root que se eligió al instalar MySQL.\n\n" +
                        "Está explicado con capturas en el punto \"Avisarle la contraseña " +
                        "a FAControl\" de la guía de instalación.",
                        titulo, MessageBoxButton.OK, MessageBoxImage.Error);
                    return false;

                default: // SinServidor
                    MessageBox.Show(
                        "No se pudo conectar con MySQL.\n\n" +
                        "Verifica que el servicio MySQL80 esté en ejecución " +
                        "(services.msc → MySQL80 → Iniciar) y vuelve a abrir FAControl.",
                        titulo, MessageBoxButton.OK, MessageBoxImage.Error);
                    return false;
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Fallo preparando la base de datos al arrancar");
            MessageBox.Show(
                "No se pudo preparar la base de datos:\n\n" + ex.Message + "\n\n" +
                "Si el usuario configurado no tiene permisos para crear bases de datos, " +
                "ejecuta scripts\\db\\001_create_schema.sql como root (ver INSTALL.md).",
                titulo, MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    /// <summary>
    /// Aplica las migraciones que falten (pedido del cliente 2026-08-06: poder
    /// actualizar FAControl sin reinstalar ni tocar los datos). Solo agrega
    /// columnas, valores de ENUM y filas de catálogo — nada de lo que el
    /// cliente cargó se borra ni se reescribe.
    ///
    /// Si falla, la app NO abre: entrar con el esquema a medio migrar daría
    /// errores sueltos y confusos en cualquier pantalla, y encima con la base
    /// del cliente de por medio. Es preferible un mensaje claro aquí.
    /// </summary>
    private async Task<bool> PonerBaseAlDiaAsync(string titulo)
    {
        try
        {
            var migrador = _servicios!.GetRequiredService<MigradorEsquema>();
            var aplicadas = await migrador.AplicarPendientesAsync();

            // Otra PC de la red ya tiene una versión más nueva: esta sigue
            // funcionando, pero le faltan pantallas y permisos. No se bloquea
            // (la base es compatible hacia atrás), se avisa.
            if (migrador.MigracionesMasNuevas.Count > 0)
            {
                Log.Warning("Esta PC tiene una version mas vieja que la base: faltan {Scripts}",
                    string.Join(", ", migrador.MigracionesMasNuevas));
                var version = System.Reflection.Assembly.GetEntryAssembly()?
                    .GetName().Version?.ToString(3) ?? "—";
                MessageBox.Show(
                    $"Esta computadora tiene FAControl {version}, pero otra computadora de la red " +
                    "ya instaló una versión más nueva." + Environment.NewLine + Environment.NewLine +
                    "Puedes seguir trabajando, pero aquí van a faltar las funciones y los permisos " +
                    "nuevos. Ejecuta el actualizador de FAControl en ESTA computadora.",
                    titulo + " — Versión desactualizada", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            if (aplicadas.Count > 0)
                Log.Information("Base actualizada: {Cantidad} migración/es aplicada/s ({Scripts})",
                    aplicadas.Count, string.Join(", ", aplicadas));

            return true;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Fallo actualizando el esquema de la base");
            MessageBox.Show(
                "FAControl se actualizó, pero no pudo acomodar la base de datos:\n\n" +
                ex.Message + "\n\n" +
                "Los datos NO se tocaron. Avísale a soporte antes de seguir usando el sistema; " +
                "mientras tanto, la versión anterior de FAControl sigue funcionando.",
                titulo + " — Actualización", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    // =================================================================
    // Punto de venta (POS-500)
    // =================================================================

    private bool _posEnganchado;

    /// <summary>
    /// Engancha la impresión del punto de venta. Se hace UNA sola vez por
    /// corrida: los ViewModels son singleton y volver a suscribirse imprimiría
    /// el ticket dos veces por cada entrada y salida del modo.
    /// </summary>
    private void PrepararPuntoDeVenta()
    {
        var servicios = _servicios!;
        if (_posEnganchado)
            return;
        _posEnganchado = true;

        var vender = servicios.GetRequiredService<FAControl.ViewModels.Pos.VenderViewModel>();
        var comprobantes = servicios.GetRequiredService<FAControl.ViewModels.Pos.ComprobantesViewModel>();
        var cuadre = servicios.GetRequiredService<FAControl.ViewModels.Pos.CuadreViewModel>();

        // La venta YA está persistida cuando llega aquí: nada de lo que pase con
        // la impresión puede afectarla.
        vender.VentaRegistrada += factura => MostrarTicket(factura, esReimpresion: false);
        // Reimprimir usa EL MISMO ticket que la venta original: el papel sale idéntico
        comprobantes.ReimpresionSolicitada += factura => MostrarTicket(factura, esReimpresion: true);
        cuadre.ImpresionSolicitada += MostrarCierre;

        // Cambiar el ITBIS o los datos del negocio se ve enseguida en Vender
        servicios.GetRequiredService<FAControl.Services.Pos.ConfiguracionNegocioService>().Cambiada +=
            () => _ = vender.RefrescarAsync();
    }

    /// <summary>
    /// Genera el ticket y lo imprime. Camino ÚNICO para la venta recién cobrada
    /// y para la reimpresión: el papel sale igual. Por defecto imprime directo,
    /// sin preguntar (pedido de Yuber 2026-07-12); la vista previa es opcional y
    /// actúa de plan B si la impresora falla.
    /// </summary>
    private void MostrarTicket(FAControl.Models.Pos.VentaResultado factura, bool esReimpresion)
    {
        var servicios = _servicios!;
        var descripcion = (esReimpresion ? "Reimpresión " : "Ticket ") + factura.NumeroFactura;
        try
        {
            var negocio = servicios.GetRequiredService<FAControl.Services.Pos.ConfiguracionNegocioService>().Actual;
            var ajustes = servicios.GetRequiredService<AjustesLocales>();
            var visual = FAControl.Printing.Pos.TicketVisualFactory.Crear(
                factura, negocio, SesionActual.Nombre, ajustes.TicketEncabezado, ajustes.TicketPie);

            // Al reimprimir siempre se muestra la vista previa: el cajero está
            // buscando ese comprobante, no cobrándole a alguien que espera.
            if (esReimpresion || ajustes.MostrarVistaPreviaTicket)
            {
                new FAControl.Views.Pos.TicketWindow(visual, descripcion, ajustes.CopiasTicket)
                    .MostrarDesdeLaPrincipal();
                return;
            }

            try
            {
                FAControl.Printing.Pos.ImpresoraTickets.ImprimirDirecto(
                    visual, descripcion, ajustes.CopiasTicket, ajustes.ImpresoraPredeterminada);
            }
            catch (Exception exImpresion)
            {
                Log.Warning(exImpresion, "Falló la impresión directa de {Descripcion}", descripcion);
                new FAControl.Views.Pos.TicketWindow(visual, descripcion, ajustes.CopiasTicket)
                    .MostrarDesdeLaPrincipal();
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error generando el ticket {Numero}", factura.NumeroFactura);
            MessageBox.Show(
                $"La factura {factura.NumeroFactura} está registrada, pero no se pudo " +
                $"generar el ticket.\n\n{ex.Message}", "FAControl — POS-500",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>
    /// Vista previa imprimible del cierre de caja. A diferencia del ticket, el
    /// cierre SIEMPRE se muestra antes de imprimir (pedido de Yuber) y respeta el
    /// tamaño de papel elegido.
    /// </summary>
    private void MostrarCierre(FAControl.Models.Pos.CuadreGeneral cierre,
        FAControl.Models.Pos.TamanoImpresion tamano)
    {
        try
        {
            var negocio = _servicios!.GetRequiredService<FAControl.Services.Pos.ConfiguracionNegocioService>().Actual;
            var visual = FAControl.Printing.Pos.CierreVisualFactory.Crear(
                cierre, negocio, SesionActual.Nombre, tamano);

            new FAControl.Views.Pos.VistaPreviaWindow(visual,
                $"Cierre de caja — {cierre.Fecha:dd/MM/yyyy}",
                $"Cierre {cierre.Fecha:yyyy-MM-dd}",
                // Solo en hoja suelta. En 80mm el rollo es continuo y paginar
                // cortaría el cierre en pedazos.
                paginar: tamano == FAControl.Models.Pos.TamanoImpresion.Carta)
                .MostrarDesdeLaPrincipal();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error generando el cierre de caja");
            MessageBox.Show($"No se pudo generar el cierre.\n\n{ex.Message}",
                "FAControl — POS-500", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Cierre de sesión de respaldo si el usuario cerró la ventana sin logout
        try
        {
            var auth = _servicios?.GetService<AuthService>();
            auth?.LogoutAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "No se pudo registrar el logout al salir");
        }

        Log.Information("FAControl finalizado");
        Log.CloseAndFlush();
        _servicios?.Dispose();
        base.OnExit(e);
    }

    private static void ConfigurarSerilog()
    {
        var carpetaLogs = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(carpetaLogs);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                Path.Combine(carpetaLogs, "facontrol-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30)
            .CreateLogger();
    }

    private static ServiceProvider ConfigurarServicios()
    {
        var servicios = new ServiceCollection();

        // Data
        servicios.AddSingleton<ConexionFactory>();
        servicios.AddSingleton<VerificadorBaseDatos>();
        // Pone la base al día al arrancar: es lo que permite actualizar la app
        // sin reinstalar ni correr aplicar.ps1 en la PC del cliente.
        servicios.AddSingleton<MigradorEsquema>();
        servicios.AddSingleton<UsuarioRepository>();
        servicios.AddSingleton<SesionRepository>();
        servicios.AddSingleton<AuditoriaRepository>();
        servicios.AddSingleton<ClienteRepository>();
        servicios.AddSingleton<PrestamoRepository>();
        servicios.AddSingleton<ReciclajeRepository>();
        servicios.AddSingleton<PrestamoActaRepository>();
        servicios.AddSingleton<PagoRepository>();
        servicios.AddSingleton<CobroRepository>();
        servicios.AddSingleton<ContadorRepository>();
        servicios.AddSingleton<DashboardRepository>();
        servicios.AddSingleton<ReporteRepository>();
        servicios.AddSingleton<ExportacionRepository>();
        // Buró de crédito (051): lee la cartera para el reporte a Equifax.
        servicios.AddSingleton<BuroRepository>();
        servicios.AddSingleton<VehiculoRepository>();
        servicios.AddSingleton<VentaVehiculoRepository>();
        servicios.AddSingleton<AlquilerRepository>();
        servicios.AddSingleton<VehiculoGastoRepository>();
        servicios.AddSingleton<NcfRepository>();
        servicios.AddSingleton<PanelDealRepository>();
        servicios.AddSingleton<ClienteDealRepository>();
        servicios.AddSingleton<DocumentoVentaRepository>();
        servicios.AddSingleton<VehiculoReparacionRepository>();
        servicios.AddSingleton<VentaPlazoRepository>();
        servicios.AddSingleton<ReporteDealRepository>();

        // ---- Punto de venta (POS-500) ----
        // Sus tablas viven en facontrol_db con prefijo pos_ (024): misma conexión
        // que el resto de la suite, y por lo tanto un solo respaldo.
        servicios.AddSingleton<FAControl.Data.Pos.ClienteRepository>();
        servicios.AddSingleton<FAControl.Data.Pos.ProductoRepository>();
        servicios.AddSingleton<FAControl.Data.Pos.FacturaRepository>();
        servicios.AddSingleton<FAControl.Data.Pos.CuadreRepository>();
        servicios.AddSingleton<FAControl.Data.Pos.AnaliticaRepository>();
        servicios.AddSingleton<FAControl.Data.Pos.ConfiguracionNegocioRepository>();
        servicios.AddSingleton<FAControl.Data.Pos.ExportacionRepository>();

        // Services
        servicios.AddSingleton<AuditoriaService>();
        servicios.AddSingleton<AuthService>();
        servicios.AddSingleton<UsuarioService>();
        servicios.AddSingleton<AutorizacionService>();
        // La ventana de autorización la abre App: ViewModels no puede
        servicios.AddSingleton<IAutorizadorAdmin, AutorizadorAdmin>();
        servicios.AddSingleton<AmortizacionService>();
        servicios.AddSingleton<ClienteService>();
        servicios.AddSingleton<PrestamoService>();
        servicios.AddSingleton<ReciclajeService>();
        servicios.AddSingleton<ContratoService>();
        // Importar préstamos (2026-09-14). Dos lectores de fotos, EN ESTE ORDEN:
        // Tesseract es el principal y el de Windows da la segunda opinión (el
        // extractor recibe los dos y compara). Viven acá por sus dependencias
        // de Windows 10 y nativas (ver MotorOcrTesseract y MotorOcrWindows).
        servicios.AddSingleton<FAControl.Services.Importacion.IMotorOcr, MotorOcrTesseract>();
        servicios.AddSingleton<FAControl.Services.Importacion.IMotorOcr, MotorOcrWindows>();
        servicios.AddSingleton<FAControl.Services.Importacion.ExtractorTexto>();
        servicios.AddSingleton<FAControl.Services.Importacion.ImportacionService>();
        servicios.AddSingleton<EmailService>();
        servicios.AddSingleton<ReporteBugRepository>();
        servicios.AddSingleton<MetadatosSoftwareService>();
        servicios.AddSingleton<ReporteBugService>();
        servicios.AddSingleton<RecordatorioService>();
        servicios.AddSingleton<FAControl.Services.Pos.RecordatorioCaducidadService>();
        servicios.AddSingleton<PagoService>();
        servicios.AddSingleton<DashboardService>();
        servicios.AddSingleton<ReporteService>();
        servicios.AddSingleton<ExportacionService>();
        servicios.AddSingleton<ReporteBuroService>();
        servicios.AddSingleton<VehiculoService>();
        servicios.AddSingleton<VentaVehiculoService>();
        servicios.AddSingleton<AlquilerService>();
        servicios.AddSingleton<VehiculoGastoService>();
        servicios.AddSingleton<NcfService>();
        servicios.AddSingleton<PanelDealService>();
        servicios.AddSingleton<ClienteDealService>();
        servicios.AddSingleton<ExpedienteService>();
        servicios.AddSingleton<VentaPlazoService>();
        servicios.AddSingleton<ReporteDealService>();

        // ---- Servicios del punto de venta ----
        // La auditoría que reciben es la COMPARTIDA de la suite: el cliente tiene
        // un solo historial, no uno por módulo.
        servicios.AddSingleton<FAControl.Services.Pos.ClienteService>();
        servicios.AddSingleton<FAControl.Services.Pos.ProductoService>();
        servicios.AddSingleton<FAControl.Services.Pos.VentaService>();
        servicios.AddSingleton<FAControl.Services.Pos.FacturaService>();
        servicios.AddSingleton<FAControl.Services.Pos.CuadreService>();
        servicios.AddSingleton<FAControl.Services.Pos.AnaliticaService>();
        servicios.AddSingleton<FAControl.Services.Pos.ConfiguracionNegocioService>();
        servicios.AddSingleton<FAControl.Services.Pos.ExportacionService>();
        servicios.AddSingleton(sp =>
            new RespaldoService(sp.GetRequiredService<ConexionFactory>().CadenaConexion));
        servicios.AddSingleton(FAControl.Common.AjustesLocales.Cargar());
        // Licencia de la instalación (4 códigos del launcher, 2026-07-27)
        servicios.AddSingleton(FAControl.Common.LicenciaLocal.Cargar());
        servicios.AddSingleton<LicenciaService>();
        servicios.AddSingleton<RecuperacionService>();
        // Asistente del cliente (bot local, sin IA): carga el guión embebido.
        servicios.AddSingleton<FAControl.Services.Asistente.AsistenteService>();
        // "Aumentar inteligencia" (capa OPCIONAL/ONLINE con la API de Claude).
        // Las herramientas envuelven Services que ya aíslan por modo y validan
        // permisos; si no hay key/activación, el asistente cae al guión offline.
        servicios.AddSingleton<FAControl.Services.IA.RegistroHerramientas>();
        servicios.AddSingleton<FAControl.Services.IA.AsistenteClaudeService>();
        // Registro de problemas que reporta el asistente (o atrapa la red de seguridad).
        servicios.AddSingleton<IncidenteService>();
        servicios.AddSingleton<FAControl.Common.IDialogService, DialogService>();
        servicios.AddSingleton<NotificadorVencidos>();
        // MISMA instancia: el guard "ya avisé hoy" vive en ella, y Configuración
        // necesita resetearlo en el notificador real, no en una copia.
        servicios.AddSingleton<FAControl.Common.IAvisoVencidos>(
            sp => sp.GetRequiredService<NotificadorVencidos>());

        // ViewModels
        // TRANSIENT: el login se abre varias veces (launcher → login, cambiar
        // usuario, cerrar sesión → launcher → login). Una ventana WPF CERRADA
        // no se puede volver a mostrar, y su VM arrastra el estado del intento
        // anterior. Cada apertura estrena ventana y VM.
        servicios.AddTransient<LoginViewModel>();
        servicios.AddSingleton<UsuariosViewModel>();
        servicios.AddSingleton<ContratosViewModel>();
        servicios.AddSingleton<ExpedienteContratoViewModel>();
        servicios.AddSingleton<ClientesViewModel>();
        servicios.AddSingleton<ClienteFichaViewModel>();
        servicios.AddSingleton<ClienteFichaDealViewModel>();
        servicios.AddSingleton<CodigosViewModel>();
        servicios.AddSingleton<ExpedienteViewModel>();
        servicios.AddSingleton<ClienteFormViewModel>();
        servicios.AddSingleton<PrestamosViewModel>();
        servicios.AddSingleton<PrestamoNuevoViewModel>();
        servicios.AddSingleton<PrestamoDetalleViewModel>();
        servicios.AddSingleton<CobrosViewModel>();
        servicios.AddSingleton<PanelViewModel>();
        servicios.AddSingleton<PanelDealViewModel>();
        servicios.AddSingleton<VehiculoFichaViewModel>();
        servicios.AddSingleton<VentaFinanciamientoViewModel>();
        servicios.AddSingleton<ContratosDealViewModel>();
        servicios.AddSingleton<ReportesDealViewModel>();
        servicios.AddSingleton<ReportesViewModel>();
        servicios.AddSingleton<HistorialViewModel>();
        servicios.AddSingleton<ReciclajeViewModel>();
        servicios.AddSingleton<FAControl.ViewModels.Importacion.ImportarPrestamosViewModel>();
        servicios.AddSingleton<ReporteBuroViewModel>();
        servicios.AddSingleton<ConfiguracionViewModel>();
        servicios.AddSingleton<ProgramadorViewModel>();
        servicios.AddSingleton<VehiculosViewModel>();
        servicios.AddSingleton<VehiculoFormViewModel>();
        servicios.AddSingleton<VentasViewModel>();
        servicios.AddSingleton<VentaNuevaViewModel>();
        servicios.AddSingleton<AlquileresViewModel>();
        servicios.AddSingleton<AlquilerNuevoViewModel>();
        servicios.AddSingleton<AlquilerDetalleViewModel>();
        servicios.AddSingleton<GastosViewModel>();
        // Páginas del punto de venta. Van agrupadas en PaginasPos para no
        // sumarle nueve parámetros más al constructor del shell.
        servicios.AddSingleton<FAControl.ViewModels.Pos.PanelViewModel>();
        servicios.AddSingleton<FAControl.ViewModels.Pos.VenderViewModel>();
        servicios.AddSingleton<FAControl.ViewModels.Pos.ClientesViewModel>();
        servicios.AddSingleton<FAControl.ViewModels.Pos.ClienteFormViewModel>();
        servicios.AddSingleton<FAControl.ViewModels.Pos.ProductosViewModel>();
        servicios.AddSingleton<FAControl.ViewModels.Pos.ProductoFormViewModel>();
        servicios.AddSingleton<FAControl.ViewModels.Pos.AlmacenViewModel>();
        servicios.AddSingleton<FAControl.ViewModels.Pos.CaducidadViewModel>();
        servicios.AddSingleton<FAControl.ViewModels.Pos.ComprobantesViewModel>();
        servicios.AddSingleton<FAControl.ViewModels.Pos.CuadreViewModel>();
        servicios.AddSingleton<FAControl.ViewModels.Pos.ReportesViewModel>();
        servicios.AddSingleton<FAControl.ViewModels.Pos.PaginasPos>();

        // El asistente vive como panel global del shell (singleton: una sola
        // conversación por sesión, compartida por todas las pantallas).
        servicios.AddSingleton<AsistenteViewModel>();

        servicios.AddSingleton<MainViewModel>();

        // Views
        // Todas TRANSIENT por la misma razón: al cerrar sesión el shell se
        // cierra y hay que estrenar uno al volver a entrar. El MainViewModel
        // sigue siendo singleton (conserva los VM de página); solo la ventana
        // se rehace, y RefrescarPermisos() la reajusta al usuario nuevo.
        servicios.AddTransient<LoginWindow>();
        servicios.AddTransient<MainWindow>();
        servicios.AddTransient<LauncherWindow>();

        return servicios.BuildServiceProvider();
    }
}
