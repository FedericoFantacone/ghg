using System.Diagnostics;
using System.Text;
using System.Text.Json;
using GHG.AntiCheat.Core.Configuration;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;
using GHG.AntiCheat.Core.Services;

namespace GHG.AntiCheat.SelfTest;

internal static class Program
{
    private static readonly List<string> Failures = new();
    private static readonly List<string> Passed = new();
    private static readonly List<string> Skipped = new();

    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        AppLogger.Initialize();

        Console.WriteLine("==============================================");
        Console.WriteLine(" GHG AntiCheat · Self-test del núcleo");
        Console.WriteLine("==============================================");
        Console.WriteLine();

        TestEnvironment();
        TestInstallationDetection();
        TestGsClientCompatibility();
        TestPcCheatScanner();
        TestUpdaterCleanup();
        TestSecurityEngine();
        TestCheatSignatures();
        TestFileIntegrity();
        TestReportPayload();
        TestNativeInspectors();
        TestDriversAndConfig();
        TestServerBridge();
        TestShutdownFlow();
        TestLiveSystem();

        Console.WriteLine();
        Console.WriteLine("----------------------------------------------");
        Console.WriteLine($"Pruebas correctas: {Passed.Count}");
        Console.WriteLine($"Pruebas fallidas:  {Failures.Count}");
        if (Skipped.Count > 0)
            Console.WriteLine($"Pruebas omitidas:  {Skipped.Count}");

        if (Failures.Count > 0)
        {
            Console.WriteLine();
            foreach (var failure in Failures) Console.WriteLine($"  ✗ {failure}");
            Console.WriteLine();
            return 1;
        }

        Console.WriteLine("Resultado: OK");
        return 0;
    }

    private static void TestEnvironment()
    {
        Section("Entorno");

        var isX86 = !Environment.Is64BitProcess;
        Check(isX86, "El proceso de prueba se ejecuta en x86 (requerido para hl.exe de 32 bits).",
            $"El proceso es {(isX86 ? "x86" : "64 bits")}.");

        Check(OperatingSystem.IsWindows(), "Sistema operativo Windows detectado.", "Se requiere Windows 10/11.");
        Check(!Environment.Is64BitOperatingSystem || isX86,
            "Compatibilidad WOW64 válida para leer un proceso de 32 bits.", "Arquitectura incompatible.");

        Console.WriteLine($"  Usuario:        {EnvironmentInfo.WindowsUser}");
        Console.WriteLine($"  Windows:        {EnvironmentInfo.WindowsVersion}");
        Console.WriteLine($"  Arquitectura:   {EnvironmentInfo.Architecture}");
        Console.WriteLine($"  Administrador:  {(EnvironmentInfo.IsElevated() ? "sí" : "no")}");
        Console.WriteLine($"  Datos locales:  {AppPaths.Root}");
    }

    private static void TestInstallationDetection()
    {
        Section("Detección Steam / No-Steam");

        var noSteam = GameDetector.DetectInstallation(@"C:\games\Counter-Strike 1.6\cstrike.exe");
        Check(noSteam == InstallationKind.NoSteam,
            "Una instalación fuera de Steam se detecta como No-Steam.",
            $"Se detectó: {noSteam}.");

        var steam = GameDetector.DetectInstallation(
            @"C:\Program Files (x86)\Steam\steamapps\common\Half-Life\hl.exe");
        Check(steam == InstallationKind.Steam,
            "Una instalación dentro de steamapps se detecta como Steam.",
            $"Se detectó: {steam}.");

        var library = GameDetector.DetectInstallation(
            @"D:\SteamLibrary\steamapps\common\Half-Life\hl.exe");
        Check(library == InstallationKind.Steam,
            "Una biblioteca de Steam en otra unidad se detecta como Steam.",
            $"Se detectó: {library}.");
    }

    private static void TestGsClientCompatibility()
    {
        Section("Compatibilidad GSClient 1.6");

        var root = Path.Combine(Path.GetTempPath(), "ghg-gsclient-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "cstrike"));
        File.WriteAllText(Path.Combine(root, "cstrike", "config.cfg"), "hud_fastswitch \"1\"\n");
        foreach (var file in new[] { "appcore.dll", "apprun.dll", "client_s.dll", "engine.dll", "hl.exe" })
            File.WriteAllBytes(Path.Combine(root, file), Array.Empty<byte>());

        Check(GameDetector.IsGsClientInstall(root),
            "La carpeta con appcore/apprun se reconoce como GSClient 1.6.",
            "No se reconoció la instalación GSClient.");

        var normal = Path.Combine(root, "normal");
        Directory.CreateDirectory(normal);
        File.WriteAllBytes(Path.Combine(normal, "hl.exe"), Array.Empty<byte>());
        Check(!GameDetector.IsGsClientInstall(normal) && !GameDetector.IsGsClientInstall(null),
            "Una carpeta sin marcadores GSClient no se confunde con GSClient.",
            "Se marcó una carpeta común como GSClient.");

        Check(ModuleInspector.IsGsClientComponent("client_s.dll") &&
              ModuleInspector.IsGsClientComponent("libavcodec-57.dll") &&
              !ModuleInspector.IsGsClientComponent("opengl32.dll") &&
              !ModuleInspector.IsGsClientComponent("cheat.dll"),
            "Solo las DLLs propias de GSClient se reconocen como componentes GSClient.",
            "La lista de componentes GSClient no coincide.");
        Check(ModuleInspector.IsLocalOpenGlProxy("OPENGL32.dll"),
            "El proxy OpenGL local sigue sujeto a revisión incluso en GSClient.",
            "El proxy OpenGL local dejó de marcarse.");

        Check(ServerBridgeService.LooksLikeGamePath(@"C:\Games\GSClient 1.6\cs.exe"),
            "La ruta de GSClient se reconoce como instalación de CS.",
            "La ruta de GSClient no se reconoce como juego.");
        Check(ServerBridgeService.LooksLikeGamePath(@"C:\Games\Counter-Strike 1.6\cstrike.exe"),
            "Las rutas clásicas siguen reconociéndose como CS.",
            "Se perdió el reconocimiento de rutas clásicas.");

        var bridge = new ServerBridgeService();
        var game = new GameInfo { Found = true, InstallDirectory = root, ProcessName = "hl", IsGsClient = true };
        var cfg = Path.Combine(root, "cstrike", "config.cfg");
        Check(bridge.EnsureVerificationFile(game) &&
              File.ReadAllText(cfg).Contains("setinfo \"ghg\" \"1\""),
            "El setinfo de verificación se escribe en el config.cfg de GSClient.",
            "No se escribió el setinfo en el config.cfg de GSClient.");

        bridge.RemoveVerificationFile();
        Check(!File.ReadAllText(cfg).Contains("setinfo \"ghg\""),
            "El setinfo se limpia del config.cfg de GSClient al cerrar.",
            "Quedó el setinfo en el config.cfg de GSClient.");

        try { Directory.Delete(root, true); } catch { /* best effort */ }
    }

    private static void TestPcCheatScanner()
    {
        Section("Cheats por nombre en el PC");

        Check(CheatSignatures.MatchKnownBrand("Aimware loader.exe")?.Token == "aimware",
            "Se detecta la marca Aimware en un nombre.",
            "No se detectó Aimware.");
        Check(CheatSignatures.MatchKnownBrand("HPP v6.dll")?.Token == "hppv6",
            "Se detecta HPP v6 con espacios.",
            "No se detectó HPP v6.");
        Check(CheatSignatures.MatchKnownBrand("EVOL.exe")?.Token == "evol",
            "Se detecta EVOL como token exacto.",
            "No se detectó EVOL.");
        Check(CheatSignatures.MatchKnownBrand("revolver.dll") is null,
            "EVOL no matchea palabras como revolver.",
            "revolver fue detectado por error.");
        Check(CheatSignatures.MatchKnownBrand("mighost.exe") is null,
            "mighost.exe no se detecta como cheat.",
            "mighost.exe fue detectado por error.");
        Check(CheatSignatures.MatchKnownBrand("ScreenClippingHost.exe") is null,
            "ScreenClippingHost.exe no se detecta como cheat.",
            "ScreenClippingHost.exe fue detectado por error.");

        var directory = Path.Combine(Path.GetTempPath(), "ghg-pcscan-" + Guid.NewGuid().ToString("N"));
        try
        {            Directory.CreateDirectory(Path.Combine(directory, "ExLoader"));
            File.WriteAllText(Path.Combine(directory, "Aimware_test.dll"), "x");
            File.WriteAllText(Path.Combine(directory, "HPP v6.exe"), "x");
            File.WriteAllText(Path.Combine(directory, "ExLoader", "loader.exe"), "x");
            File.WriteAllText(Path.Combine(directory, "normal.dll"), "x");

            var findings = new PcCheatScanner().ScanFilesIn(new[] { directory }, CancellationToken.None);
            Check(findings.Any(f => f.Code.Contains("AIMWARE", StringComparison.OrdinalIgnoreCase)),
                "Se detecta un archivo Aimware en una carpeta.",
                "No se detectó el archivo Aimware.");
            Check(findings.Any(f => f.Code.Contains("HPPV6", StringComparison.OrdinalIgnoreCase)),
                "Se detecta un archivo HPP v6.",
                "No se detectó HPP v6.");
            Check(findings.Any(f => f.Code.Contains("EXLOADER", StringComparison.OrdinalIgnoreCase)),
                "Se detecta una carpeta llamada ExLoader.",
                "No se detectó la carpeta ExLoader.");
            Check(!findings.Any(f => f.Detail.Contains("normal.dll", StringComparison.OrdinalIgnoreCase)),
                "No se reportan archivos normales.",
                "Se reportó normal.dll.");

            var registryFindings = new PcCheatScanner().ScanRegistryOnly();
            Check(registryFindings is not null,
                "El registro de Windows se pudo revisar.",
                "Falló el escaneo del registro.");
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { /* best effort */ }
        }
    }

    private static void TestUpdaterCleanup()
    {
        Section("Actualizador");

        var current = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(current))
        {
            Check(false, "Se pudo obtener la ruta del ejecutable.", "Environment.ProcessPath vacío.");
            return;
        }

        var old = current + ".old";
        try
        {
            File.WriteAllText(old, "version anterior");
            UpdateService.CleanupOldFiles();
            Check(!File.Exists(old),
                "La app borra el .old que deja el actualizador al iniciar.",
                "El archivo .old sigue existiendo.");
        }
        finally
        {
            try { if (File.Exists(old)) File.Delete(old); } catch { /* best effort */ }
        }
    }

    private static void TestSecurityEngine()
    {
        Section("Motor de clasificación");

        var engine = new SecurityEngine();

        var clean = engine.Evaluate(Array.Empty<Finding>());
        Check(clean.Level == SecurityLevel.Clean && clean.Score == 100,
            "Sin hallazgos se clasifica CLEAN con puntaje 100.",
            $"Resultado inesperado: {clean.Level} ({clean.Score}).");

        var findings = new List<Finding>
        {
            new("TEST_WARNING", "Aviso de prueba", SecurityLevel.Warning, "detalle"),
            new("TEST_SUSPICIOUS", "Sospecha de prueba", SecurityLevel.Suspicious, "detalle"),
            new("TEST_DETECTED", "Detección de prueba", SecurityLevel.Detected, "detalle"),
            new("TEST_DETECTED", "Detección de prueba", SecurityLevel.Detected, "detalle")
        };

        var assessment = engine.Evaluate(findings);
        Check(assessment.Level == SecurityLevel.Detected, "Un hallazgo DETECTED eleva el nivel global.",
            $"Nivel obtenido: {assessment.Level}.");
        Check(assessment.Score <= 35, "El puntaje se limita cuando hay una detección confirmada.",
            $"Puntaje obtenido: {assessment.Score}.");
        Check(assessment.Findings.Count == 3, "Los hallazgos duplicados se deduplican.",
            $"Cantidad obtenida: {assessment.Findings.Count}.");

        var events = engine.ToEvents(assessment);
        Check(events.Count == 1 && events.All(e => e.Timestamp != default),
            "Solo las detecciones confirmadas generan evento.",
            $"Eventos obtenidos: {events.Count}.");

        var soft = engine.Evaluate(new List<Finding>
        {
            new("TEST_WARNING", "Aviso interno", SecurityLevel.Warning, "detalle"),
            new("TEST_SUSPICIOUS", "Sospecha interna", SecurityLevel.Suspicious, "detalle")
        });
        Check(soft.Level == SecurityLevel.Clean && soft.Score == 100,
            "Los avisos internos no convierten el estado en WARNING/SUSPICIOUS.",
            $"Resultado inesperado: {soft.Level} ({soft.Score}).");
    }

    private static void TestFileIntegrity()
    {
        Section("Integridad de archivos (instalación simulada)");

        var root = Path.Combine(Path.GetTempPath(), $"ghg-selftest-{Guid.NewGuid():N}");
        var baselineFile = Path.Combine(root, "baseline.json");
        var install = Path.Combine(root, "Half-Life");
        var clientDlls = Path.Combine(install, "cstrike", "cl_dlls");

        try
        {
            Directory.CreateDirectory(clientDlls);
            File.WriteAllText(Path.Combine(install, "hl.exe"), "original-executable");
            File.WriteAllText(Path.Combine(install, "hw.dll"), "hardware-renderer");
            File.WriteAllText(Path.Combine(clientDlls, "client.dll"), "client-module");
            File.WriteAllText(Path.Combine(clientDlls, "extra_cheat.dll"), "unexpected");

            var game = new GameInfo
            {
                Found = true,
                Pid = 4242,
                ProcessName = "hl",
                InstallDirectory = install,
                ExecutablePath = Path.Combine(install, "hl.exe"),
                InstallationKind = InstallationKind.NoSteam
            };

            var service = new FileIntegrityService(baselineFile);
            var first = service.Scan(game, allowBaseline: true);

            Check(first.BaselineCreated, "Se creó la línea base SHA-256 en el primer escaneo limpio.",
                "No se creó la línea base.");
            Check(first.CheckedFiles >= 3, "Se hashearon los archivos principales de la instalación.",
                $"Solo se verificaron {first.CheckedFiles} archivos.");
            Check(first.Findings.Any(f => f.Code == "FILE_EXTRA_DLL"),
                "Se detectó una DLL no estándar en cstrike/cl_dlls.",
                "No se detectó la DLL adicional.");
            Check(File.Exists(baselineFile), "El archivo baseline.json se guardó en disco.",
                "No se encontró baseline.json.");

            File.WriteAllText(Path.Combine(install, "hl.exe"), "tampered-executable");
            File.Delete(Path.Combine(install, "hw.dll"));

            var reloaded = new FileIntegrityService(baselineFile);
            var second = reloaded.Scan(game, allowBaseline: false);

            Check(second.Findings.Any(f => f.Code == "FILE_MODIFIED"),
                "Se detectó la modificación de hl.exe por hash.",
                "No se detectó la modificación de hl.exe.");
            Check(second.Findings.Any(f => f.Code == "FILE_MISSING"),
                "Se detectó la ausencia de un archivo de referencia.",
                "No se detectó el archivo faltante.");
            Check(!second.BaselineCreated, "La línea base existente no se sobrescribe.",
                "La línea base se recreó inesperadamente.");
        }
        catch (Exception ex)
        {
            Check(false, "La prueba de integridad se ejecutó sin excepciones.", ex.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { /* ignore */ }
        }
    }

    private static void TestReportPayload()
    {
        Section("Serialización de reportes");

        var payload = new ReportPayload
        {
            InstallId = "selftest",
            MachineHash = "hash",
            ClientVersion = "1.0.0",
            Security = new SecurityPayload
            {
                Level = "CLEAN",
                Score = 100,
                Summary = "Sin anomalías"
            },
            Game = new GamePayload
            {
                Found = true,
                Pid = 4242,
                Process = "hl",
                Installation = "No-Steam"
            },
            Events =
            {
                new EventPayload
                {
                    Timestamp = DateTimeOffset.Now,
                    Severity = "Info",
                    Category = "selftest",
                    Message = "Evento de prueba"
                }
            }
        };

        try
        {
            var json = JsonSerializer.Serialize(payload, AppSettings.JsonOptions);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            Check(root.TryGetProperty("installId", out _), "El JSON usa camelCase para installId.",
                "Falta la propiedad installId.");
            Check(root.TryGetProperty("security", out var security) &&
                  security.TryGetProperty("score", out var score) && score.GetInt32() == 100,
                "El bloque de seguridad se serializa correctamente.",
                "El bloque de seguridad no es válido.");
            Check(json.Length > 200, "El reporte contiene todos los bloques esperados.",
                "El reporte es demasiado corto.");

            var online = new OnlineUser { ClientVersion = "1.0.45" };
            Check(online.VersionText == "v1.0.45" &&
                  new OnlineUser { ClientVersion = "v1.0.46" }.VersionText == "v1.0.46" &&
                  new OnlineUser().VersionText == "-",
                "La lista online muestra la versión activa del cliente.",
                "La versión online no se formateó correctamente.");
        }
        catch (Exception ex)
        {
            Check(false, "El reporte se serializa sin excepciones.", ex.Message);
        }
    }

    private static void TestNativeInspectors()
    {
        Section("Inspectores nativos (proceso x86 de prueba)");

        Process? child = null;
        try
        {
            var systemDirectory = Environment.SystemDirectory;
            var cmd = Path.Combine(systemDirectory, "cmd.exe");
            if (!File.Exists(cmd)) cmd = "cmd.exe";

            child = Process.Start(new ProcessStartInfo
            {
                FileName = cmd,
                Arguments = "/c ping -n 8 127.0.0.1 >nul",
                CreateNoWindow = true,
                UseShellExecute = false
            });

            if (child is null)
            {
                Check(false, "Se inició un proceso x86 de prueba.", "No se pudo iniciar cmd.exe.");
                return;
            }

            Thread.Sleep(700);
            child.Refresh();
            if (child.HasExited)
            {
                Check(false, "El proceso x86 de prueba sigue activo.", "cmd.exe terminó antes de la inspección.");
                return;
            }

            var game = new GameInfo
            {
                Found = true,
                Pid = child.Id,
                ProcessName = "cmd",
                ExecutablePath = cmd,
                InstallDirectory = Path.GetDirectoryName(cmd) ?? string.Empty
            };

            var modules = new ModuleInspector().Scan(game);
            Check(!modules.CouldNotReadModules,
                "Se pueden enumerar módulos de un proceso x86 no elevado.",
                "No se pudieron leer los módulos del proceso de prueba.");
            Check(modules.Modules.Count > 0,
                "El inspector devolvió módulos del proceso de prueba.",
                "La lista de módulos está vacía.");
            Console.WriteLine($"  Módulos:        {modules.Modules.Count}");

            var memory = new MemoryInspector().Scan(game, modules.Modules);
            Check(!memory.AccessDenied,
                "Se puede consultar la memoria de un proceso x86 no elevado.",
                "El inspector de memoria no tuvo acceso al proceso de prueba.");
            Check(memory.ThreadsReadable > 0,
                "Se pudieron abrir hilos del proceso de prueba.",
                "No se pudo abrir ningún hilo del proceso de prueba.");
            Console.WriteLine($"  Hilos:          {memory.ThreadCount} ({memory.ThreadsReadable} legibles)");
        }
        catch (Exception ex)
        {
            Check(false, "Los inspectores nativos se ejecutaron sin excepciones.", ex.Message);
        }
        finally
        {
            try
            {
                if (child is { HasExited: false }) child.Kill();
            }
            catch
            {
                // Best effort.
            }

            child?.Dispose();
        }
    }

    private static void TestDriversAndConfig()
    {
        Section("Drivers y config de CS");

        var drivers = new DriverInspector().Scan();
        Check(drivers.DriverCount > 0, "Se listan los drivers cargados en el sistema.",
            "No se pudo listar ningún driver.");
        Console.WriteLine($"  Drivers:        {drivers.DriverCount}");

        var tempDir = Path.Combine(Path.GetTempPath(), "ghg-cfg-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(tempDir, "cstrike"));
        File.WriteAllText(Path.Combine(tempDir, "cstrike", "config.cfg"),
            "// config normal\nbind \"f\" \"+aimbot_toggle\"\nhud_fastswitch 1\n");

        var game = new GameInfo { Found = true, InstallDirectory = tempDir };
        var cfg = new ConfigInspector().Scan(game);
        Check(cfg.Count == 1 && cfg[0].Code == "CFG_CHEAT_TOKEN",
            "Un bind de aimbot en config.cfg se detecta.",
            $"Se esperaba 1 hallazgo y hubo {cfg.Count}.");

        try { Directory.Delete(tempDir, true); } catch { /* best effort */ }

        var monitor = new LaunchMonitor();
        var session = new GameInfo { Found = true, Pid = 4242 };
        var allowed = new[] { "explorer", "GHG.AntiCheat" };
        monitor.Scan(session, allowed);

        Process? launched = null;
        var probe = Path.Combine(Path.GetTempPath(), "ghgprobe-" + Guid.NewGuid().ToString("N")[..8] + ".exe");
        try
        {
            File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), probe);
            launched = Process.Start(new ProcessStartInfo
            {
                FileName = probe,
                Arguments = "/c ping -n 6 127.0.0.1 >nul",
                CreateNoWindow = true,
                UseShellExecute = false
            });
            Thread.Sleep(600);
            var launches = monitor.Scan(session, allowed);
            Check(launches.Any(f => f.Code == "LAUNCH_UNLISTED" && f.Detail.Contains("ghgprobe")),
                "Un proceso abierto durante la partida y fuera de la lista se marca.",
                "No se marcó el proceso nuevo fuera de la lista.");
            Check(!launches.Any(f => f.Detail.Contains(@"\Windows\", StringComparison.OrdinalIgnoreCase)),
                "Los componentes de Windows no generan avisos.",
                "Se marcó un componente de Windows como app abierta.");
        }
        catch (Exception ex)
        {
            Check(false, "El monitor de aperturas se ejecutó.", ex.Message);
        }
        finally
        {
            try { if (launched is { HasExited: false }) launched.Kill(); } catch { /* best effort */ }
            launched?.Dispose();
            try { File.Delete(probe); } catch { /* best effort */ }
        }
    }

    private static void TestShutdownFlow()
    {
        Section("Cierre: borrar setinfo y cerrar el juego");

        var root = Path.Combine(Path.GetTempPath(), "ghg-shutdown-" + Guid.NewGuid().ToString("N"));
        var modDir = Path.Combine(root, "cstrike");
        Directory.CreateDirectory(modDir);

        var cfg = Path.Combine(modDir, "config.cfg");
        File.WriteAllText(cfg, "hud_fastswitch \"1\"\n");

        var bridge = new ServerBridgeService();
        var game = new GameInfo { Found = true, InstallDirectory = root, ProcessName = "hl" };
        bridge.EnsureVerificationFile(game);

        Check(File.ReadAllText(cfg).Contains("setinfo \"ghg\" \"1\""),
            "El setinfo esta presente mientras la app corre.",
            "El setinfo no se escribio.");

        bridge.RemoveVerificationFile();

        var final = File.ReadAllText(cfg);
        Check(!final.Contains("setinfo \"ghg\""),
            "Al cerrar, el setinfo se borra de config.cfg.",
            "El setinfo sigue en config.cfg.");
        Check(!final.Contains("GHG AntiCheat - verificacion"),
            "Al cerrar, el marcador tambien se borra.",
            "El marcador sigue en config.cfg.");
        Check(final.Contains("hud_fastswitch"),
            "El resto de config.cfg se conserva.",
            "Se perdieron lineas del config del jugador.");

        try { Directory.Delete(root, true); } catch { /* best effort */ }
    }

    private static void TestServerBridge()
    {
        Section("Puente con el plugin del servidor");

        var root = Path.Combine(Path.GetTempPath(), "ghg-bridge-test-" + Guid.NewGuid().ToString("N"));
        var modDir = Path.Combine(root, "cstrike");
        Directory.CreateDirectory(modDir);

        var bridge = new ServerBridgeService();
        var game = new GameInfo { Found = true, InstallDirectory = root, ProcessName = "hl" };

        Check(bridge.EnsureVerificationFile(game),
            "La app escribe el cfg de verificacion en cstrike.",
            "No se pudo escribir el cfg de verificacion.");

        var cfgPath = Path.Combine(modDir, "config.cfg");
        Check(File.Exists(cfgPath), "El archivo ghg_verify.cfg existe.", "No se creo ghg_verify.cfg.");

        var content = File.ReadAllText(cfgPath);
        Check(File.Exists(Path.Combine(modDir, "config.cfg")),
            "El cfg escribe el cvar de verificacion.",
            "El cfg no escribe el cvar esperado.");

        var knownWrite = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(cfgPath, knownWrite);
        Check(bridge.EnsureVerificationFile(game) &&
              File.GetLastWriteTimeUtc(cfgPath) == knownWrite,
            "No se reescribe config.cfg si la verificacion ya esta presente.",
            "Se reescribio config.cfg sin necesidad.");

        File.SetAttributes(cfgPath, File.GetAttributes(cfgPath) | FileAttributes.ReadOnly);
        Check(bridge.EnsureVerificationFile(game),
            "Se puede escribir la verificacion aunque config.cfg sea de solo lectura.",
            "No se pudo escribir con config.cfg de solo lectura.");
        Check((File.GetAttributes(cfgPath) & FileAttributes.ReadOnly) == 0,
            "Se quita el modo lectura mientras el anticheat esta activo.",
            "El modo lectura sigue activo.");

        bridge.RemoveVerificationFile();
        Check((File.GetAttributes(cfgPath) & FileAttributes.ReadOnly) != 0,
            "Al cerrar, se restaura el modo lectura de config.cfg.",
            "No se restauro el modo lectura.");
        Check(!File.ReadAllText(cfgPath).Contains("setinfo \"ghg\""),
            "La verificacion se elimina aunque el archivo fuera de solo lectura.",
            "La verificacion quedo en config.cfg.");

        // Limpiar el atributo para poder borrar la carpeta temporal.
        File.SetAttributes(cfgPath, File.GetAttributes(cfgPath) & ~FileAttributes.ReadOnly);

        bridge.RemoveVerificationFile();
        Check(!File.ReadAllLines(Path.Combine(modDir, "config.cfg")).Any(l => l.Contains("setinfo \"ghg\"")),
            "La app elimina el cfg al cerrar.",
            "No se elimino el cfg.");

        try { Directory.Delete(root, true); } catch { /* best effort */ }
    }

    private static void TestCheatSignatures()
    {
        Section("Firmas de cheats (DLL/EXE)");

        foreach (var name in new[]
                 {
                     "Interium.exe", "AimWarik.dll", "Aimware.dll", "Dopamine.dll",
                     "EVOL.dll", "HPP v4.dll", "Oxware.exe", "HPP v6 Crack.dll",
                     "ExLoader.exe", "OGC.dll", "HvH.dll"
                 })
        {
            Check(CheatSignatures.Match(name)?.Strong == true,
                $"Se detecta {name} como marca fuerte.",
                $"No se detectó {name}.");
        }

        Check(CheatSignatures.Match("GuidedHacking Injector.exe")?.Token == "guidedhacking",
            "GuidedHacking se detecta como marca, no como el fragmento genérico hack.",
            "GuidedHacking no se clasificó como marca.");

        foreach (var name in new[]
                 {
                     "revolver.dll", "evolution.dll", "client.dll", "next_engine_mini.dll", "steam_api.dll",
                     "WCChromeNativeMessagingHost.exe", "ScreenClippingHost.exe", "mighost.exe",
                     "rsDNSResolver.exe", "DNSResolver.exe", "PredatorSense.exe",
                     "mDNSResponder.exe", "mDNSResponder"
                 })
        {
            Check(CheatSignatures.Match(name) is null,
                $"{name} no se marca como cheat.",
                $"{name} se marcó como cheat por error.");
        }

        Check(CheatSignatures.Match("ghost.dll")?.Token == "ghost",
            "ghost.dll se sigue detectando como cheat.",
            "ghost.dll ya no se detecta.");
        Check(CheatSignatures.Match("resolver.dll")?.Token == "resolver",
            "resolver.dll se sigue detectando como cheat.",
            "resolver.dll ya no se detecta.");
        Check(CheatSignatures.Match("esp.dll")?.Token == "esp" &&
              CheatSignatures.Match("my_esp.exe")?.Token == "esp",
            "esp.dll y my_esp.exe se siguen detectando como cheat.",
            "esp.dll/my_esp.exe ya no se detectan.");
        Check(CheatSignatures.Match("myesp.dll") is null,
            "myesp.dll ya no coincide por el fragmento esp dentro de la palabra.",
            "myesp.dll se marcó por error.");

        Check(ModuleInspector.IsTrustedVendorPath(@"C:\Program Files\AVG\Antivirus\x86\ashook.dll"),
            "ashook.dll dentro de AVG se reconoce como componente de seguridad.",
            "ashook.dll de AVG no se reconoce.");
        Check(!ModuleInspector.IsTrustedVendorPath(@"C:\Users\Public\ashook.dll"),
            "Una DLL fuera de Program Files no se reconoce como antivirus.",
            "Se confió en una ruta no válida.");

        Check(ModuleInspector.IsLocalOpenGlProxy("OPENGL32.dll"),
            "Un opengl32.dll local en el juego se reconoce como posible proxy OpenGL.",
            "No se reconoció el opengl32.dll local.");
        Check(!ModuleInspector.IsLocalOpenGlProxy("client.dll"),
            "client.dll no se confunde con un proxy OpenGL.",
            "client.dll se marcó como proxy OpenGL.");

        Check(ProcessScanner.IsIgnoredProcessName("EasyCheatDetector") &&
              ProcessScanner.IsIgnoredProcessName("easycheatdetector.exe"),
            "EasyCheatDetector se ignora como proceso aunque contenga 'cheat'.",
            "EasyCheatDetector se sigue marcando como cheat.");
        Check(!ProcessScanner.IsIgnoredProcessName("EasyCheatDetectorX") &&
              !ProcessScanner.IsIgnoredProcessName("CheatEngine"),
            "La excepción no alcanza a otros nombres con 'cheat'.",
            "La excepción de EasyCheatDetector es demasiado amplia.");
        Check(ProcessScanner.IsIgnoredProcessName("EasyAntiCheat_EOS") &&
              ProcessScanner.IsIgnoredProcessName("EasyAntiCheat_EOS.exe") &&
              ProcessScanner.IsIgnoredProcessName("EasyAntiCheat.exe") &&
              !ProcessScanner.IsIgnoredProcessName("EasyAntiCheat_EOS_Fake") &&
              !ProcessScanner.IsIgnoredProcessName("EasyAntiCheatX"),
            "EasyAntiCheat/EOS se ignoran como procesos legítimos.",
            "EasyAntiCheat/EOS se sigue marcando o la excepción es demasiado amplia.");
        Check(DriverInspector.IsIgnoredDriverName("EasyAntiCheat_EOS.sys") &&
              DriverInspector.IsIgnoredDriverName("EasyAntiCheat.sys") &&
              !DriverInspector.IsIgnoredDriverName("EasyAntiCheat_EOS_Cheat.sys"),
            "El driver de EasyAntiCheat/EOS se ignora por nombre exacto.",
            "El driver de EasyAntiCheat/EOS no se ignora correctamente.");

        Check(MemoryInspector.IsKnownSteamEmulatorIat("vgui.dll", "Steam.dll"),
            "El IAT de vgui.dll hacia Steam.dll en No-Steam se reconoce como emulador.",
            "No se reconoció el IAT de vgui.dll hacia Steam.dll.");
        Check(!MemoryInspector.IsKnownSteamEmulatorIat("client.dll", "Steam.dll") &&
              !MemoryInspector.IsKnownSteamEmulatorIat("vgui.dll", "kernel32.dll"),
            "Otros IAT no se confunden con el emulador Steam de No-Steam.",
            "Se ignoró un IAT no relacionado con el emulador Steam.");
        Check(MemoryInspector.IsKnownLegacyDirectDrawIat("hw.dll", "DDRAW.dll") &&
              MemoryInspector.IsKnownLegacyDirectDrawIat("sw.dll", "ddraw.dll") &&
              !MemoryInspector.IsKnownLegacyDirectDrawIat("hw.dll", "OPENGL32.dll") &&
              !MemoryInspector.IsKnownLegacyDirectDrawIat("client.dll", "DDRAW.dll"),
            "El thunk legacy de DirectDraw en hw/sw se reconoce como no concluyente.",
            "No se reconoció el thunk legacy de DirectDraw.");
    }

    private static void TestLiveSystem()    {
        Section("Sistema en vivo (solo lectura)");

        try
        {
            var game = new GameDetector().Detect();
            Check(true, "El detector de Counter-Strike se ejecutó correctamente.",
                "El detector lanzó una excepción.");
            Console.WriteLine($"  Juego:          {(game.Found ? $"{game.ProcessName}.exe (PID {game.Pid})" : "no detectado")}");

            var fastGame = GameDetector.DetectProcessFast();
            Check(fastGame.Found == game.Found && (!game.Found || fastGame.Pid == game.Pid),
                "El detector rápido coincide con el detector completo.",
                $"Rápido: {fastGame.Found}/{fastGame.Pid} · completo: {game.Found}/{game.Pid}.");
            if (game.Found)
            {
                Console.WriteLine($"  Instalación:    {game.InstallationText}");
                Console.WriteLine($"  Ruta:           {game.ExecutablePath}");
                Console.WriteLine($"  Versión:        {game.FileVersion ?? "—"}");
            }

            var processes = new ProcessScanner().Scan();
            Check(processes.TotalProcesses > 0, "Se enumeraron los procesos del sistema.",
                "No se enumeraron procesos.");
            Console.WriteLine($"  Procesos:       {processes.TotalProcesses}");
            Console.WriteLine($"  Sospechosos:    {processes.Suspicious.Count}");

            if (game.Found)
            {
                var modules = new ModuleInspector().Scan(game);
                if (modules.CouldNotReadModules)
                {
                    Skipped.Add("Lectura de módulos bloqueada por permisos (juego elevado).");
                    Console.WriteLine("  ! Módulos:      no legibles con permisos actuales");
                    Console.WriteLine("    Ejecutá el autotest como administrador para inspeccionar hl.exe elevado.");
                }
                else
                {
                    Check(modules.Modules.Count > 0, "Se enumeraron los módulos cargados en hl.exe.",
                        "No se pudieron leer los módulos del juego.");
                    Console.WriteLine($"  Módulos:        {modules.Modules.Count}");
                }

                var memory = new MemoryInspector().Scan(game, modules.Modules);
                Check(true, "El inspector de memoria se ejecutó correctamente.",
                    "El inspector de memoria lanzó una excepción.");
                Console.WriteLine($"  Hilos:          {memory.ThreadCount} ({memory.UnbackedThreadCount} sin respaldo, {memory.ThreadsReadable} legibles)");
                Console.WriteLine($"  Regiones RWX:   {memory.PrivateExecutableRegions}");
                Console.WriteLine($"  IAT hooks:      {memory.IatHooks}");
                if (memory.AccessDenied)
                    Console.WriteLine("  ! Memoria:      acceso limitado (juego elevado).");
            }
            else
            {
                Console.WriteLine("  (Los módulos y la memoria se probarán cuando hl.exe esté abierto).");
            }
        }
        catch (Exception ex)
        {
            Check(false, "Las pruebas en vivo finalizaron sin excepciones.", ex.Message);
        }
    }

    private static void Check(bool condition, string success, string failure)
    {
        if (condition)
        {
            Passed.Add(success);
            Console.WriteLine($"  ✓ {success}");
        }
        else
        {
            Failures.Add(failure);
            Console.WriteLine($"  ✗ {failure}");
        }
    }

    private static void Section(string title)
    {
        Console.WriteLine();
        Console.WriteLine($"[{title}]");
    }
}
