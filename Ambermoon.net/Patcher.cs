using Ambermoon.Data;
using Ambermoon.Data.Enumerations;
using Ambermoon.Render;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Ambermoon;

file class SafeHttpClient(HttpClientHandler handler, bool disposeHandler = false) : HttpClient(handler, disposeHandler)
{
    protected override void Dispose(bool disposing)
    {
        try
        {
            base.Dispose(disposing);
        }
        catch
        {
            // ignore
        }
    }
}

internal class Patcher(IGameRenderView renderView, string patcherPath, TextureAtlasManager textureAtlasManager)
{
    // The newest releases first. The list (instead of releases/latest) also works if the latest flag is on another
    // release of the repository (e.g. Ambermoon DC), drafts and pre-releases are skipped.
    const string ReleasesUrl = "https://api.github.com/repos/Pyrdacor/Ambermoon.net/releases?per_page=5";
    static readonly Regex ReleaseTagRegex = new(@"^v([0-9]+)\.([0-9]+)\.([0-9]+)$");
    const int ErrorCancelled = 1223; // the user declined the admin rights
    sealed record ReleasePackage(Version Version, string DownloadUrl, long Size, string Sha256);
    ReleasePackage release;
    bool needsElevation = false;
    IColoredRect background = null;
    readonly List<ILayerSprite> borders = [];
    readonly List<UI.UIText> texts = [];
    Render.Cursor cursor = null;
    readonly static Size windowSize = new(16, 8);
    readonly static Rect windowArea = new
    (
        (Global.VirtualScreenWidth - windowSize.Width * 16) / 2,
        (Global.VirtualScreenHeight - windowSize.Height * 16) / 2 - 8,
        windowSize.Width * 16,
        windowSize.Height * 16
    );
    readonly static Rect clientArea = new(windowArea.X + 16, windowArea.Y + 16, windowArea.Width - 32, windowArea.Height - 32);
    GameLanguage language = GameLanguage.English;
    readonly List<UI.Button> buttons = [];
    readonly List<IColoredRect> buttonBackgrounds = [];
    readonly List<IColoredRect> filledAreas = [];
    Action clickHandler = null;
    long ticks = 0;
    readonly object uiLock = new();
    bool finished = false;
    readonly Queue<Action> uiChanges = [];

    void CleanUpTextsAndButtons(bool locked = false)
    {
        if (!locked)
            Monitor.Enter(uiLock);

        try
        {
            foreach (var text in texts)
                text?.Destroy();

            texts.Clear();

            foreach (var button in buttons)
                button?.Destroy();

            buttons.Clear();

            foreach (var buttonBackground in buttonBackgrounds)
                buttonBackground?.Delete();

            buttonBackgrounds.Clear();

            foreach (var filledArea in filledAreas)
                filledArea?.Delete();

            filledAreas.Clear();
        }
        finally
        {
            if (!locked)
                Monitor.Exit(uiLock);
        }
    }

    void EnsureWindow()
    {
        CleanUpTextsAndButtons();

        if (background != null)
            return;

        var culture = CultureInfo.DefaultThreadCurrentCulture ?? CultureInfo.CurrentCulture;
        var cultureName = culture?.Name ?? "";
        language = cultureName == "de" || cultureName.StartsWith("de-") ? GameLanguage.German :
            cultureName == "fr" || cultureName.StartsWith("fr-") ? GameLanguage.French :
            cultureName == "pl" || cultureName.StartsWith("pl-") ? GameLanguage.Polish :
            cultureName == "cs" || cultureName.StartsWith("cs-") ? GameLanguage.Czech :
            cultureName == "es" || cultureName.StartsWith("es-") ? GameLanguage.Spanish : GameLanguage.English;
        var textureAtlas = textureAtlasManager.GetOrCreate(Layer.UI);
        var spriteFactory = renderView.SpriteFactory;
        var layer = renderView.GetLayer(Layer.UI);
        cursor = new Render.Cursor(renderView, renderView.GameData.CursorHotspots, textureAtlasManager);

        #region Window
        void AddBorder(UIGraphic frame, int column, int row)
        {
            var sprite = spriteFactory.CreateLayered(16, 16);
            sprite.Layer = layer;
            sprite.TextureAtlasOffset = textureAtlas.GetOffset(274u + (uint)frame);
            sprite.PaletteIndex = 0;
            sprite.X = windowArea.X + column * 16;
            sprite.Y = windowArea.Y + row * 16;
            sprite.Visible = true;
            borders.Add(sprite);
        }
        // 4 corners
        AddBorder(UIGraphic.FrameUpperLeft, 0, 0);
        AddBorder(UIGraphic.FrameUpperRight, windowSize.Width - 1, 0);
        AddBorder(UIGraphic.FrameLowerLeft, 0, windowSize.Height - 1);
        AddBorder(UIGraphic.FrameLowerRight, windowSize.Width - 1, windowSize.Height - 1);
        // top and bottom border
        for (int i = 0; i < windowSize.Width - 2; ++i)
        {
            AddBorder(UIGraphic.FrameTop, i + 1, 0);
            AddBorder(UIGraphic.FrameBottom, i + 1, windowSize.Height - 1);
        }
        // left and right border
        for (int i = 0; i < windowSize.Height - 2; ++i)
        {
            AddBorder(UIGraphic.FrameLeft, 0, i + 1);
            AddBorder(UIGraphic.FrameRight, windowSize.Width - 1, i + 1);
        }
        background = FillArea(new Rect(windowArea.X + 16, windowArea.Y + 16,
            windowSize.Width * 16 - 32, windowSize.Height * 16 - 32), GetPaletteColor(28), 0);
        #endregion
    }

    static readonly Dictionary<GameLanguage, string[]> Texts = new()
    {
        { GameLanguage.German, new string[]
            {
                "Willst du den Patcher verwenden? Die Startzeit wird leicht erhöht und man benötigt Internetzugriff. Neue Versionen werden dann aber automatisch erkannt und können direkt installiert werden.",
                "Falls du den Patcher später nutzen möchtest, kannst du ihn in der Konfigurationsdatei 'ambermoon.cfg' manuell aktivieren.",
                "Weiter per Klick",
                "Eine neue Version ist verfügbar! Möchtest du sie jetzt herunterladen und installieren?",
                "Die neue Version wurde nicht gefunden. Bitte melde das an Pyrdacor (trobt(at)web.de).",
                "Fehler beim Herunterladen der neuen Version. Versuche es später nochmal oder lade sie dir manuell herunter.",
                "Ambermoon {0} wird heruntergeladen ...",
                "{0} von {1}",
                "Fertig",
                "Download abbrechen",
                "Fehler beim Patchen. Bitte lade dir die neuste Version manuell herunter."
            }
        },
        { GameLanguage.English, new string[]
            {
                "Do you want to use the patcher? It slightly increases startup time and you need internet access. But new versions will then be detected automatically and can be installed directly.",
                "If you decide to use the patcher later, you can activate it in the config file 'ambermoon.cfg' manually.",
                "Click to continue",
                "A new version is available! Do you want to download and install it now?",
                "The new version was not found. Please report this to Pyrdacor (trobt(at)web.de).",
                "Failed to download the new version. Please try again later or download it manually.",
                "Downloading Ambermoon {0} ...",
                "{0} of {1}",
                "Done",
                "Cancel download",
                "Failed to apply patch. Please download the most recent version manually."
            }
        },
        { GameLanguage.French, new string[]
            {
                "Voulez-vous utiliser le patcheur ? Cela augmente légèrement le temps de démarrage et vous avez besoin d'un accès à l'internet. Mais les nouvelles versions seront alors détectées automatiquement et pourront être installées directement.",
                "Si vous décidez d'utiliser le patcheur plus tard, vous pouvez l'activer manuellement dans le fichier de configuration 'ambermoon.cfg'.",
                "Cliquez pour continuer",
                "Une nouvelle version est disponible ! Voulez-vous la télécharger et l'installer maintenant ?",
                "La nouvelle version n'a pas été trouvée. Veuillez le signaler à Pyrdacor (trobt(at)web.de).",
                "Le téléchargement de la nouvelle version a échoué. Veuillez réessayer plus tard ou la télécharger manuellement.",
                "Télécharger Ambermoon {0} ...",
                "{0} de {1}",
                "Terminé",
                "Annuler",
                "Échec de l'application du correctif. Veuillez télécharger manuellement la version la plus récente."
            }
        },
        { GameLanguage.Polish, new string[]
            {
                "Czy chcesz używać patchera? Nieznacznie wydłuża to czas uruchamiania i wymaga dostępu do Internetu. Nowe wersje będą jednak wykrywane i możliwe do pobrania  automatycznie.",
                "Jeśli zdecydujesz się użyć patchera później, możesz aktywować go ręcznie w pliku konfiguracyjnym \"ambermoon.cfg\".",
                "Kliknij, aby kontynuować",
                "Dostępna jest nowa wersja! Czy chcesz ją pobrać i zainstalować?",
                "Nowa wersja nie została znaleziona. Prosimy o zgłoszenie tego do Pyrdacora (trobt(at)web.de).",
                "Nie udało się pobrać nowej wersji. Spróbuj ponownie później lub pobierz ją ręcznie.",
                "Pobieranie Ambermoon {0} ...",
                "{0} z {1}",
                "Gotowe",
                "Anuluj pobieranie",
                "Nie udało się zastosować poprawki. Pobierz najnowszą wersję ręcznie."
            }
        },
        { GameLanguage.Czech, new string[]
	            {
					"Chcete použít patcher? Mírně prodlužuje dobu spuštění a potřebujete přístup k internetu. Nové verze se pak ale rozpoznají automaticky a lze je nainstalovat přímo.",
					"Pokud se rozhodnete patcher používat později, můžete jej aktivovat v konfiguračním souboru 'ambermoon.cfg' ručně.",
					"Klikněte pro pokračování",
					"Nová verze je k dispozici! Chcete ji stáhnout a nainstalovat nyní?",
					"Nová verze nebyla nalezena. Nahlaste to prosím společnosti Pyrdacor (trobt(at)web.de).",
					"Nepodařilo se stáhnout novou verzi. Zkuste to prosím později nebo ji stáhněte ručně.",
					"Stahuji Ambermoon {0} ...",
					"{0} z {1}",
					"Hotovo",
					"Zrušit stahování",
					"Nepodařilo se aplikovat záplatu. Stáhněte si prosím nejnovější verzi ručně."
				}
        },
        { GameLanguage.Spanish, new string[]
            {
                "¿Quieres usar el patcher? Alarga un poco el tiempo de inicio y necesitas acceso a internet. A cambio, las nuevas versiones se detectarán automáticamente y podrán instalarse directamente.",
                "Si más adelante decides usar el patcher, puedes activarlo manualmente en el archivo de configuración 'ambermoon.cfg'.",
                "Haz clic para continuar",
                "¡Hay una nueva versión disponible! ¿Quieres descargarla e instalarla ahora?",
                "No se ha encontrado la nueva versión. Por favor, comunícaselo a Pyrdacor (trobt(at)web.de).",
                "Error al descargar la nueva versión. Vuelve a intentarlo más tarde o descárgala manualmente.",
                "Descargando Ambermoon {0} ...",
                "{0} de {1}",
                "Hecho",
                "Cancelar descarga",
                "Error al aplicar el parche. Descarga manualmente la versión más reciente."
            }
        }
		};

    enum TextId
    {
        WantToUsePatcher,
        UsePatcherLater,
        ContinueWithClick,
        NewVersionAvailable,
        VersionNotFound,
        FailedToDownload,
        Downloading,
        Progress,
        Done,
        AbortButton,
        FailedToPatch
    }

    string GetText(TextId index)
    {
        return Texts[language][(int)index];
    }

    public void AskToUsePatcher(Action patchAction, Action cleanUpAction)
    {
        EnsureWindow();

        AddText("Patcher", new Rect(clientArea.X, clientArea.Y + 4, clientArea.Width, 7), Data.Enumerations.Color.Yellow, TextAlign.Center);
        AddText(GetText(TextId.WantToUsePatcher), new Rect(clientArea.X + 4, clientArea.Y + 18, clientArea.Width - 8, 42), Data.Enumerations.Color.White);
        AddButton(ButtonType.Yes, clientArea.X + clientArea.Width / 2 - 40, clientArea.Y + 76, () =>
        {
            clickHandler = null;
            CleanUpTextsAndButtons();
            patchAction?.Invoke();
        });
        AddButton(ButtonType.No, clientArea.X + clientArea.Width / 2 + 8, clientArea.Y + 76, () =>
        {
            finished = true;
            CleanUpTextsAndButtons();
            AddText(GetText(TextId.UsePatcherLater), new Rect(clientArea.X + 4, clientArea.Y + 18, clientArea.Width - 8, 42), Data.Enumerations.Color.White);
            AddText(GetText(TextId.ContinueWithClick), new Rect(clientArea.X, clientArea.Y + 64, clientArea.Width, 7), Data.Enumerations.Color.White, TextAlign.Center);
            clickHandler = cleanUpAction;
        });
    }

    UI.Button AddButton(ButtonType buttonType, int x, int y, Action buttonAction, byte displayLayer = 20, bool locked = false)
    {
        if (!locked)
            Monitor.Enter(uiLock);

        try
        {
            buttonBackgrounds.Add(FillArea(new Rect(x, y, UI.Button.Width, UI.Button.Height), Ambermoon.Render.Color.Black, displayLayer, true));
            var button = new UI.Button(renderView, new Position(x, y), textureAtlasManager);
            button.ButtonType = buttonType;
            button.DisplayLayer = (byte)(displayLayer + 1);
            button.LeftClickAction = buttonAction;
            button.Visible = true;
            buttons.Add(button);
            return button;
        }
        finally
        {
            if (!locked)
                Monitor.Exit(uiLock);
        }
    }

    public void CheckPatches(Action<bool> closeAppAction, Action noPatchAction, ref int timeout, bool? useProxy, string proxy)
    {
        useProxy = useProxy == true && !string.IsNullOrWhiteSpace(proxy);
		string version;
		var handler = new HttpClientHandler
		{
			UseProxy = useProxy.Value,
            Proxy = useProxy.Value ? new WebProxy(proxy) : null
		};
		using var httpClient = new SafeHttpClient(handler);

        try
        {
            httpClient.Timeout = TimeSpan.FromMilliseconds(timeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, ReleasesUrl);
            request.Headers.UserAgent.ParseAdd("Ambermoon.net-Patcher"); // the GitHub API rejects requests without user agent
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = httpClient.SendAsync(request).Result;

            if (response.StatusCode != HttpStatusCode.OK)
            {
                handler?.Dispose();
                noPatchAction?.Invoke();
                return;
            }

            var newestRelease = FindNewestRelease(response.Content.ReadAsStringAsync().Result);
            var assemblyVersion = Assembly.GetEntryAssembly().GetName().Version;
            var installedVersion = new Version(assemblyVersion.Major, assemblyVersion.Minor, Math.Max(0, assemblyVersion.Build));

            if (newestRelease == null || newestRelease.Version <= installedVersion)
            {
                finished = true;
                handler?.Dispose();
                noPatchAction?.Invoke();
                return;
            }

            release = newestRelease;
            version = release.Version.ToString(3);
        }
        catch (Exception ex)
        {
            if (useProxy == true) // if failed with proxy, retry without proxy
            {
                handler?.Dispose();
                CheckPatches(closeAppAction, noPatchAction, ref timeout, false, null);
                return;
            }

            finished = true;

            if (ex is TaskCanceledException || (ex is AggregateException aex && aex.InnerException is TaskCanceledException))
            {
                if (timeout < 2000)
                    timeout = Math.Min(2000, timeout + 250);

                Console.WriteLine("Server connection timed out. No check for patches possible.");
            }
            else
            {
                Console.WriteLine("Error determining available patches: " + ex.ToString());
            }

            handler?.Dispose();
            noPatchAction?.Invoke();
            return;
        }

        // On Windows the patcher asks for admin rights if needed (e.g. if installed in the program files).
        needsElevation = !TestWritePermission();

        if (needsElevation && !OperatingSystem.IsWindows())
        {
            Console.WriteLine($"There is a new version but the patcher has no write permission to the installation directory \"{Configuration.ExecutableDirectoryPath}\". Make the directory writable to allow the patcher to update the files.");
            handler?.Dispose();
            noPatchAction?.Invoke();
            return;
        }

        EnsureWindow();

        var textArea = new Rect(clientArea.X + 4, clientArea.Y + 18, clientArea.Width - 8, 42);

        AddText($"Ambermoon.net {version}", new Rect(clientArea.X, clientArea.Y + 4, clientArea.Width, 7), Data.Enumerations.Color.Yellow, TextAlign.Center);
        AddText(GetText(TextId.NewVersionAvailable), textArea, Data.Enumerations.Color.White);
        AddButton(ButtonType.Yes, clientArea.X + clientArea.Width / 2 - 40, clientArea.Y + 76, () =>
        {
            StartDownload(handler, version, textArea, closeAppAction, noPatchAction);
        });
        AddButton(ButtonType.No, clientArea.X + clientArea.Width / 2 + 8, clientArea.Y + 76, () =>
        {
            finished = true;
            handler?.Dispose();
            noPatchAction?.Invoke();
        });
    }

    void StartDownload(HttpClientHandler handler, string version, Rect textArea, Action<bool> closeAppAction, Action noPatchAction)
    {
        CleanUpTextsAndButtons();
        AddText(string.Format(GetText(TextId.Downloading), version), new Rect(clientArea.X, clientArea.Y + 4, clientArea.Width, 7), Data.Enumerations.Color.LightGreen, TextAlign.Center);
        AddSunkenBox(new Rect(clientArea.X + 3, clientArea.Y + 31, clientArea.Width - 6, 18));
        var textProgressInBytes = AddText("", new Rect(clientArea.X + 54, clientArea.Y + 32 + 20, clientArea.Width - 58, 7), Data.Enumerations.Color.White, TextAlign.Right);
        var textProgress = AddText("0%", new Rect(clientArea.X + 4, clientArea.Y + 32 + 20, 50, 7), Data.Enumerations.Color.White, TextAlign.Left, 51);
        var progressBar = FillArea(new Rect(clientArea.X + 4, clientArea.Y + 32, 0, 16), Ambermoon.Render.Color.Green, 2);
        filledAreas.Add(progressBar);
        var cancellationTokenSource = new CancellationTokenSource();
        var downloadClient = new SafeHttpClient(handler, true) { Timeout = TimeSpan.FromMinutes(60) }; // limit to 1h download time
        var package = new MemoryStream();
        long? totalSize = null;
        float totalProgress = 0.0f;
        long totalBytes = 0;
        var statusCode = HttpStatusCode.OK;

        static string MBString(long bytes)
        {
            return $"{bytes / (1024 * 1024)}.{Util.Floor((float)(bytes % (1024 * 1024)) / (1024 * 1024) * 10.0f)} MB";
        }

        lock (uiLock)
        {
            // added with the next update, not while the yes button is still processing its click
            uiChanges.Enqueue(() =>
            {
                if (finished)
                    return;

                var button = AddButton(ButtonType.DisarmTrap, clientArea.X + clientArea.Width / 2 - UI.Button.Width / 2, clientArea.Y + 78, () =>
                {
                    cancellationTokenSource.Cancel();
                }, 20, true);
                button.Tooltip = GetText(TextId.AbortButton);
                button.TooltipColor = Data.Enumerations.Color.LightRed;
                button.TooltipOffset = new Position(0, -4);
            });
        }

        // The progress handlers run on thread pool threads, maybe in parallel and out of order.
        // They only update the display, the download is finished after awaiting it below.
        var progress = new Progress<float>(value =>
        {
            lock (uiLock)
            {
                if (finished || value <= totalProgress)
                    return;

                float shownProgress = totalProgress = Math.Min(1.0f, value);

                uiChanges.Enqueue(() =>
                {
                    progressBar.Resize(Util.Round((clientArea.Width - 8) * shownProgress), progressBar.Height);
                    textProgress.SetText(renderView.TextProcessor.CreateText($"{Util.Round(shownProgress * 100.0f)}%"));
                });
            }
        });
        var progressInBytes = new Progress<long>(bytes =>
        {
            lock (uiLock)
            {
                if (finished || totalSize is not > 0 || bytes <= totalBytes)
                    return;

                totalBytes = bytes;

                string sizeString = bytes switch
                {
                    < 1024 => $"{bytes} B",
                    < 1024 * 1024 => $"{bytes / 1024} KB",
                    _ => MBString(bytes)
                };
                string text = string.Format(GetText(TextId.Progress), sizeString, MBString(totalSize.Value));

                uiChanges.Enqueue(() => textProgressInBytes.SetText(renderView.TextProcessor.CreateText(text)));
            }
        });

        void Finish(Action newClickHandler, Action uiChange)
        {
            lock (uiLock)
            {
                finished = true;
                clickHandler = newClickHandler;
                uiChanges.Enqueue(uiChange);
            }
        }

        void ShowError(TextId textId)
        {
            Finish(noPatchAction, () =>
            {
                CleanUpTextsAndButtons(true);
                AddText(GetText(textId), textArea, Data.Enumerations.Color.LightRed, TextAlign.Left, 50, true);
                AddText(GetText(TextId.ContinueWithClick), new Rect(clientArea.X, clientArea.Y + 64, clientArea.Width, 7),
                    Data.Enumerations.Color.White, TextAlign.Center, 50, true);
            });
        }

        Task.Run(async () =>
        {
            bool completed = false;

            try
            {
                completed = await downloadClient.DownloadAsync(release.DownloadUrl, package, progress, progressInBytes,
                    size => totalSize = size, code => statusCode = code, cancellationTokenSource.Token);
            }
            catch (Exception ex)
            {
                if (!cancellationTokenSource.IsCancellationRequested)
                    Console.WriteLine("Error downloading the new version: " + ex.Message);
            }
            finally
            {
                downloadClient.Dispose();
            }

            if (cancellationTokenSource.IsCancellationRequested)
            {
                package.Dispose();
                Finish(null, () => noPatchAction?.Invoke());
                return;
            }

            if (!completed)
            {
                package.Dispose();
                ShowError(statusCode == HttpStatusCode.NotFound ? TextId.VersionNotFound : TextId.FailedToDownload);
                return;
            }

            string packagePath;
            long packageSize = package.Length;

            try
            {
                packagePath = SavePackage(package);
            }
            catch (Exception ex)
            {
                Console.WriteLine("The downloaded version can't be used: " + ex.Message);
                ShowError(TextId.FailedToDownload);
                return;
            }
            finally
            {
                package.Dispose();
            }

            Finish(() => RunPatcher(packagePath, closeAppAction), () =>
            {
                buttons.ForEach(b => b?.Destroy());
                buttons.Clear();
                buttonBackgrounds.ForEach(b => b?.Delete());
                buttonBackgrounds.Clear();
                progressBar.Resize(clientArea.Width - 8, progressBar.Height);
                textProgress.SetText(renderView.TextProcessor.CreateText(GetText(TextId.Done)));
                string sizeString = MBString(packageSize);
                textProgressInBytes.SetText(renderView.TextProcessor.CreateText(string.Format(GetText(TextId.Progress), sizeString, sizeString)));
                AddText(GetText(TextId.ContinueWithClick), new Rect(clientArea.X, clientArea.Y + 78, clientArea.Width, 7),
                    Data.Enumerations.Color.White, TextAlign.Center, 50, true);
            });
        });
    }

    /// <summary>
    /// Checks the size and checksum of the downloaded package and stores it in the update directory.
    /// </summary>
    string SavePackage(MemoryStream package)
    {
        if (release.Size > 0 && package.Length != release.Size)
            throw new InvalidDataException($"The size is {package.Length} bytes instead of {release.Size} bytes.");

        if (release.Sha256 != null)
        {
            package.Position = 0;
            string hash = Convert.ToHexString(SHA256.HashData(package));

            if (!string.Equals(hash, release.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The checksum does not match.");
        }

        CleanUpUpdateFiles();
        Directory.CreateDirectory(UpdateDirectory);
        string packagePath = Path.Combine(UpdateDirectory, GetPatchFileName());
        package.Position = 0;

        using var file = File.Create(packagePath);
        package.CopyTo(file);

        return packagePath;
    }

    Render.Color GetPaletteColor(byte colorIndex)
    {
        var paletteData = renderView.GraphicInfoProvider.Palettes[renderView.GraphicInfoProvider.PrimaryUIPaletteIndex].Data;
        return new Render.Color
        (
            paletteData[colorIndex * 4 + 0],
            paletteData[colorIndex * 4 + 1],
            paletteData[colorIndex * 4 + 2],
            paletteData[colorIndex * 4 + 3]
        );
    }

    IColoredRect FillArea(Rect area, Render.Color color, byte displayLayer = 1, bool locked = false)
    {
        if (!locked)
            Monitor.Enter(uiLock);

        try
        {
            var filledArea = renderView.ColoredRectFactory.Create(area.Width, area.Height, color, displayLayer);
            filledArea.Layer = renderView.GetLayer(Layer.UI);
            filledArea.X = area.Left;
            filledArea.Y = area.Top;
            filledArea.Visible = true;
            return filledArea;
        }
        finally
        {
            if (!locked)
                Monitor.Exit(uiLock);
        }
    }

    UI.UIText AddText(string text, Rect area, Data.Enumerations.Color color, TextAlign textAlign = TextAlign.Left, byte displayLayer = 50, bool locked = false)
    {
        if (!locked)
            Monitor.Enter(uiLock);

        try
        {
            var uiText = new UI.UIText(renderView, (byte)(renderView.GraphicInfoProvider.DefaultTextPaletteIndex - 1),
                renderView.TextProcessor.WrapText(renderView.TextProcessor.CreateText(text, '?'),
                area, new Size(Global.GlyphWidth, Global.GlyphLineHeight)), Global.GetTextRect(renderView, area), displayLayer);
            uiText.SetTextColor(color);
            uiText.SetTextAlign(textAlign);
            uiText.Visible = true;
            texts.Add(uiText);
            return uiText;
        }
        finally
        {
            if (!locked)
                Monitor.Exit(uiLock);
        }
    }

    void AddSunkenBox(Rect area, byte displayLayer = 1, byte fillColorIndex = 27)
    {
        lock (uiLock)
        {
            var darkBorderColor = GetPaletteColor(26);
            var brightBorderColor = GetPaletteColor(31);
            var fillColor = GetPaletteColor(fillColorIndex);

            // upper dark border
            filledAreas.Add(FillArea(new Rect(area.X, area.Y, area.Width - 1, 1), darkBorderColor, displayLayer));
            // left dark border
            filledAreas.Add(FillArea(new Rect(area.X, area.Y + 1, 1, area.Height - 2), darkBorderColor, displayLayer));
            // fill
            filledAreas.Add(FillArea(new Rect(area.X + 1, area.Y + 1, area.Width - 2, area.Height - 2), fillColor, displayLayer));
            // right bright border
            filledAreas.Add(FillArea(new Rect(area.Right - 1, area.Y + 1, 1, area.Height - 2), brightBorderColor, displayLayer));
            // lower bright border
            filledAreas.Add(FillArea(new Rect(area.X + 1, area.Bottom - 1, area.Width - 1, 1), brightBorderColor, displayLayer));
        }
    }

    public void CleanUp(bool cleanUpCursor)
    {
        clickHandler = null;
        background?.Delete();
        background = null;

        foreach (var border in borders)
            border?.Delete();

        borders.Clear();

        CleanUpTextsAndButtons();

        if (cleanUpCursor)
            cursor?.Destroy();
    }

    /// <summary>
    /// Newest published release with a package for this platform, null if there is none.
    /// </summary>
    static ReleasePackage FindNewestRelease(string releasesJson)
    {
        using var document = JsonDocument.Parse(releasesJson);
        string fileName = GetPatchFileName();
        ReleasePackage newestRelease = null;

        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean())
                continue;

            var match = ReleaseTagRegex.Match(release.GetProperty("tag_name").GetString() ?? "");

            if (!match.Success)
                continue;

            var version = new Version(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), int.Parse(match.Groups[3].Value));

            if (newestRelease != null && version <= newestRelease.Version)
                continue;

            // a release whose package for this platform is missing (e.g. still uploading) is skipped
            foreach (var asset in release.GetProperty("assets").EnumerateArray())
            {
                if (asset.GetProperty("name").GetString() == fileName)
                {
                    // GitHub provides the checksum as "sha256:<hex>"
                    string digest = asset.TryGetProperty("digest", out var digestProperty) && digestProperty.ValueKind == JsonValueKind.String
                        ? digestProperty.GetString() : null;
                    string sha256 = digest != null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..] : null;
                    long size = asset.TryGetProperty("size", out var sizeProperty) && sizeProperty.ValueKind == JsonValueKind.Number
                        ? sizeProperty.GetInt64() : 0;
                    newestRelease = new(version, asset.GetProperty("browser_download_url").GetString(), size, sha256);
                    break;
                }
            }
        }

        return newestRelease;
    }

    static string GetPatchFileName()
    {
        if (OperatingSystem.IsMacOS())
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.Arm || RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
                return "Ambermoon.net-Mac-ARM.zip";
            else
                return "Ambermoon.net-Mac.zip";
        }
        else if (OperatingSystem.IsWindows())
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.X86)
                return "Ambermoon.net-Windows32Bit.zip";
            else
                return "Ambermoon.net-Windows.zip";
        }
        else
        {
            return "Ambermoon.net-Linux.tar.gz";
        }
    }

    public void OnMouseDown(Position position, MouseButtons buttons)
    {
        if (clickHandler != null)
        {
            var oldHandler = clickHandler;
            clickHandler();
            if (clickHandler == oldHandler)
                clickHandler = null;
            return;
        }

        position = renderView.ScreenToGame(position);

        lock (uiLock)
        {
            foreach (var button in this.buttons.ToList())
            {
                if (!button.Disabled && button.Area.Contains(position))
                {
                    if (buttons == MouseButtons.Left)
                        button.LeftMouseDown(position, (uint)(ticks & uint.MaxValue));
                    else if (buttons == MouseButtons.Right)
                        button.RightMouseDown(position, (uint)(ticks & uint.MaxValue));
                    return;
                }
            }
        }
    }

    public void OnMouseUp(Position position, MouseButtons buttons)
    {
        position = renderView.ScreenToGame(position);

        lock (uiLock)
        {
            foreach (var button in this.buttons.ToList())
            {
                if (buttons == MouseButtons.Left)
                    button.LeftMouseUp(position, (uint)(ticks & uint.MaxValue));
                else if (buttons == MouseButtons.Right)
                    button.RightMouseUp(position, (uint)(ticks & uint.MaxValue));
            }
        }
    }

    public void OnMouseMove(Position position, MouseButtons buttons)
    {
        lock (uiLock)
        {
            cursor.UpdatePosition(position, null);

            position = renderView.ScreenToGame(position);

            foreach (var button in this.buttons.ToList())
                button.Hover(position);
        }
    }

    public void Update(double deltaTime)
    {
        lock (uiLock)
        {
            while (uiChanges.Count != 0)
            {
                uiChanges.Dequeue()?.Invoke();
            }
        }

        ticks += Util.Round(GameCore.TicksPerSecond * (float)deltaTime);
    }

    public void Render()
    {
        lock (uiLock)
        {
            renderView.Render(new FloatPosition());
        }
    }

    static bool TestWritePermission()
    {
        var installDirectory = Configuration.ExecutableDirectoryPath;
        string dummyFile = Path.Combine(installDirectory, "patcher-test.txt");

        // First we try to create a dummy file in the install directory.
        // If this fails, the patcher won't be able to replace the files.
        try
        {
            if (File.Exists(dummyFile))
                File.Delete(dummyFile);
            File.WriteAllText(dummyFile, "write access test");
            return true;
        }
        catch (Exception ex)
        {
            if (ex is SecurityException || ex is IOException || ex is UnauthorizedAccessException)
                return false; // we expect one of these when the user has no write permission

            Console.WriteLine($"Unexpected file write error: {ex}"); // this would be an unexpected error, so we log it

            return false;
        }
        finally
        {
            try
            {
                if (File.Exists(dummyFile))
                    File.Delete(dummyFile);
            }
            catch
            {
                // ignore
            }
        }

    }

    /// <summary>
    /// Temporary directory for the downloaded package and the patcher of the new version.
    /// </summary>
    static string UpdateDirectory
    {
        get
        {
            // per user, as the temp directory might be shared (e.g. /tmp on Linux)
            string userName = string.Concat(Environment.UserName.Where(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_'));
            return Path.Combine(Path.GetTempPath(), "Ambermoon.net-update-" + userName);
        }
    }

    /// <summary>
    /// Removes the files of the last update. Files which are still in use are kept until the next time.
    /// </summary>
    public static void CleanUpUpdateFiles()
    {
        try
        {
            if (Directory.Exists(UpdateDirectory))
                Directory.Delete(UpdateDirectory, true);
        }
        catch
        {
            // e.g. the patcher is still running
        }
    }

    void RunPatcher(string packagePath, Action<bool> resultHandler)
    {
        string installDirectory = Configuration.ExecutableDirectoryPath;
        string newPatcherPath = null;

        // The patcher of the new version is preferred. It has the newest fixes and also updates the installed patcher.
        try
        {
            newPatcherPath = ExtractPatcher(packagePath);
        }
        catch (Exception ex)
        {
            Console.WriteLine("Unable to extract the patcher of the new version: " + ex.Message);
        }

        foreach (var path in new[] { newPatcherPath, patcherPath })
        {
            if (path == null)
                continue;

            try
            {
                StartPatcher(path, packagePath, installDirectory, needsElevation);
                resultHandler?.Invoke(true);
                return;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
            {
                Console.WriteLine("The patcher was not allowed to run with admin rights.");
                break; // don't ask again for the other patcher
            }
            catch (Exception ex)
            {
                // e.g. the temp directory is mounted with noexec on Linux
                Console.WriteLine($"Unable to start the patcher \"{path}\": {ex.Message}");
            }
        }

        Console.WriteLine("Please update the game manually.");
        CleanUpTextsAndButtons();
        AddText(GetText(TextId.FailedToPatch),
            new Rect(clientArea.X + 4, clientArea.Y + 18, clientArea.Width - 8, 42), Data.Enumerations.Color.LightRed);
        AddText(GetText(TextId.ContinueWithClick), new Rect(clientArea.X, clientArea.Y + 64, clientArea.Width, 7),
            Data.Enumerations.Color.White, TextAlign.Center);
        clickHandler = () => resultHandler?.Invoke(false);

        static void StartPatcher(string fileName, string packagePath, string installDirectory, bool elevate)
        {
            var proc = new Process();
            proc.StartInfo.FileName = fileName;
            // ArgumentList quotes and escapes them correctly (e.g. a path like "D:\")
            proc.StartInfo.ArgumentList.Add(packagePath);
            proc.StartInfo.ArgumentList.Add(installDirectory);

            if (OperatingSystem.IsWindows())
            {
                // Shell execute gives the patcher its own console window. Admin rights are only requested
                // if the game is installed in a protected folder (e.g. the program files).
                proc.StartInfo.UseShellExecute = true;

                if (elevate)
                    proc.StartInfo.Verb = "runas";
            }
            else
            {
                // Shell execute only supports the verb "open" here (others throw), and it would hand a file
                // without the executable flag to xdg-open (or open), so the patcher is executed directly.
                File.SetUnixFileMode(fileName, File.GetUnixFileMode(fileName) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
                proc.StartInfo.UseShellExecute = false;
            }

            proc.Start();
        }
    }

    /// <summary>
    /// Extracts the patcher from the downloaded package into the update directory.
    /// Returns null if the package doesn't contain it.
    /// </summary>
    static string ExtractPatcher(string packagePath)
    {
        string patcherFileName = OperatingSystem.IsWindows() ? "AmbermoonPatcher.exe" : "AmbermoonPatcher";
        string targetPath = Path.Combine(Path.GetDirectoryName(packagePath), patcherFileName);
        using var stream = File.OpenRead(packagePath);

        static string NormalizeName(string name)
        {
            name = name.Replace('\\', '/');

            while (name.StartsWith("./"))
                name = name[2..];

            return name;
        }

        if (packagePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = new ZipArchive(stream);
            var entry = zip.Entries.FirstOrDefault(entry => NormalizeName(entry.FullName) == patcherFileName);

            if (entry == null)
                return null;

            entry.ExtractToFile(targetPath, true);

            return targetPath;
        }

        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var tar = new TarReader(gzip);
        TarEntry tarEntry;

        while ((tarEntry = tar.GetNextEntry()) != null)
        {
            if ((tarEntry.EntryType == TarEntryType.RegularFile || tarEntry.EntryType == TarEntryType.V7RegularFile) &&
                NormalizeName(tarEntry.Name) == patcherFileName)
            {
                tarEntry.ExtractToFile(targetPath, true);

                return targetPath;
            }
        }

        return null;
    }
}
