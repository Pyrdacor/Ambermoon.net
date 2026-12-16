using Ambermoon;
using Ambermoon.Frontend;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Android.Views.InputMethods;
using Firebase;
using Firebase.Crashlytics;
using Java.Interop;
using Silk.NET.Windowing.Sdl.Android;

#if DEBUG
[assembly: Application(Debuggable = true)]
#else
[assembly: Application(Debuggable = false)]
#endif

namespace AmbermoonAndroid;

[Activity(Label = "@string/app_name", MainLauncher = true, ScreenOrientation = ScreenOrientation.Landscape, Exported = true)]
public class MainActivity : SilkActivity, GestureDetector.IOnGestureListener
{
    private GameWindow gameWindow;
    private MusicManager musicManager;
    private GestureDetector gestureDetector;
    private ScaleGestureDetector scaleGestureDetector;
    private InputMethodManager imm;
    private ConsoleOverlayManager console;
    private EditText hiddenEditText;
    private string lastInputText = "";
    private readonly Handler longPressHandler;
    const int LongPressDelay = 300;
    private SurfaceView sdlSurfaceView;
    private readonly int[] surfaceViewLocation = new int[2];

    public MainActivity()
    {
        Console.SetOut(new AndroidConsole(nameof(AmbermoonAndroid) + "_Info"));
        Console.SetError(new AndroidConsole(nameof(AmbermoonAndroid) + "_Error"));

        longPressHandler = new Handler(Looper.MainLooper);
    }

    private sealed class PinchListener(MainActivity activity) : ScaleGestureDetector.SimpleOnScaleGestureListener
    {
        public override bool OnScale(ScaleGestureDetector detector)
        {
            var focus = activity.ToSurfacePosition(detector.FocusX, detector.FocusY);
            activity.gameWindow.OnPinchZoom(detector.ScaleFactor, focus);
            return true;
        }
    }

    public override bool DispatchTouchEvent(MotionEvent e)
    {
        scaleGestureDetector?.OnTouchEvent(e);

        switch (e.Action)
        {
            case MotionEventActions.Down:
                if (e.PointerCount == 1)
                    HandleTouchDown(e.GetX(), e.GetY());
                break;
            case MotionEventActions.Move:
                if (e.PointerCount == 1)
                    HandleTouchMove(e.GetX(), e.GetY());
                break;
            case MotionEventActions.Up:
                if (e.PointerCount == 1)
                    HandleTouchUp(e.GetX(), e.GetY());
                break;
        }

        if (gestureDetector != null)
        {
            gestureDetector.OnTouchEvent(e);
        }
        return base.DispatchTouchEvent(e);
    }

    public override bool OnTouchEvent(MotionEvent e)
    {
        if (gestureDetector != null)
        {
            gestureDetector.OnTouchEvent(e);
            return true;
        }

        return base.OnTouchEvent(e);
    }

    private void NameResetHandler()
    {
        RunOnUiThread(() => Title = "Ambermoon");
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        musicManager?.Stop();
    }

    protected override void OnCreate(Bundle savedInstanceState)
    {
        string version;

        if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu)
        {
#pragma warning disable CA1416 // Validate platform compatibility
            version = PackageManager?.GetPackageInfo(new VersionedPackage(PackageName, 0), PackageManager.PackageInfoFlags.Of(PackageInfoFlagsLong.None)).VersionName ?? "1.0";
#pragma warning restore CA1416 // Validate platform compatibility
        }
        else
        {
#pragma warning disable CS0618 // Type or member is obsolete
            version = PackageManager?.GetPackageInfo(PackageName, 0).VersionName ?? "1.0";
#pragma warning restore CS0618 // Type or member is obsolete
        }

        gameWindow = new(RunOnUiThread, $"Ambermoon V{version}",
            (keyboardRequested, text) =>
            {
                if (keyboardRequested)
                    ShowKeyboard(text);
                else
                    HideKeyboard();
            },
            (showConsole) =>
            {
                if (showConsole)
                    console?.Show();
                else
                    console?.Hide();
            },
            (cheatsEnabled) =>
            {
                console?.SetToggleButtonVisible(cheatsEnabled);
            }
        );

        gameWindow.OpenDonationLink += () =>
        {
            string url = "https://www.pyrdacor.net/donate";
            Intent intent = new Intent(Intent.ActionView);
            intent.SetData(Android.Net.Uri.Parse(url));
            StartActivity(intent);
        };

        ActionBar?.Hide();
        Title = "Ambermoon";

        base.OnCreate(savedInstanceState);

        // Firebase Crash Analytics
        FirebaseApp.InitializeApp(this);
        FirebaseCrashlytics.Instance.SetCrashlyticsCollectionEnabled(Java.Lang.Boolean.True);
        FirebaseCrashlytics.Instance.SendUnsentReports();

        AppDomain.CurrentDomain.UnhandledException += (_, e) => CurrentDomain_UnhandledException(this, e);

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            PrintException(e.Exception);
            e.SetObserved(); // Prevent the app from crashing
        };

        AndroidEnvironment.UnhandledExceptionRaiser += (_, e) =>
        {
            PrintException(e.Exception);
            e.Handled = true; // Prevent the app from crashing
        };

        gestureDetector = new GestureDetector(this, this);
        scaleGestureDetector = new ScaleGestureDetector(this, new PinchListener(this));

        console = ConsoleOverlayManager.GetInstance(this);
        console.Initialize();

        console.OnKeyPress += HandleCheatKeyPress;

        Cheats.Initialize(console);
    }

    public void ShowKeyboard(string text)
    {
        RunOnUiThread(() =>
        {
            hiddenEditText.Visibility = ViewStates.Visible;
            hiddenEditText.Focusable = true;
            hiddenEditText.FocusableInTouchMode = true;
            hiddenEditText.Text = lastInputText = text;
            hiddenEditText.SetSelection(hiddenEditText.Text.Length);
            hiddenEditText.SetCursorVisible(true);
            hiddenEditText.RequestFocus();
            imm.ShowSoftInput(hiddenEditText, ShowFlags.Forced);
            hiddenEditText.Focusable = false;
            hiddenEditText.FocusableInTouchMode = false;
        });
    }

    public void HideKeyboard()
    {
        RunOnUiThread(() =>
        {
            imm.HideSoftInputFromWindow(hiddenEditText.WindowToken, 0);
            hiddenEditText.ClearFocus();
            hiddenEditText.Text = lastInputText = "";
            hiddenEditText.Visibility = ViewStates.Invisible;
        });
    }

    public class CustomOnKeyListener : Java.Lang.Object, View.IOnKeyListener
    {
        private readonly Action<Keycode, KeyEventActions> _onKeyAction;

        public CustomOnKeyListener(Action<Keycode, KeyEventActions> onKeyAction)
        {
            _onKeyAction = onKeyAction;
        }

        public bool OnKey(View v, Keycode keyCode, KeyEvent e)
        {
            _onKeyAction?.Invoke(keyCode, e.Action);
            return true; // Indicate the event was handled
        }
    }

    public class EditorActionListener : Java.Lang.Object, TextView.IOnEditorActionListener
    {
        private readonly Func<TextView, ImeAction, KeyEvent, bool> _callback;

        public EditorActionListener(Func<TextView, ImeAction, KeyEvent, bool> callback)
        {
            _callback = callback;
        }

        public bool OnEditorAction(TextView v, ImeAction actionId, KeyEvent e)
        {
            return _callback(v, actionId, e);
        }
    }

    public override bool DispatchKeyEvent(KeyEvent e)
    {
        if (hiddenEditText is null || e is null || hiddenEditText.Visibility != ViewStates.Visible || e.Action != KeyEventActions.Down)
        {
            return base.DispatchKeyEvent(e);
        }

        if (e.KeyCode == Keycode.Del)
        {
            if (lastInputText is not null && lastInputText.Length > 0)
            {
                hiddenEditText.Text = lastInputText[..^1];
                hiddenEditText.SetSelection(hiddenEditText.Text.Length);
                return true;
            }
        }
        else if (e.KeyCode == Keycode.Enter && lastInputText is not null && lastInputText.Length > 0)
        {
            HideKeyboard();
            gameWindow?.OnKeyDown(Key.Return);
            return true;
        }

        return base.DispatchKeyEvent(e);
    }

    public void ToggleConsole() => console?.Toggle();
    public void LogToConsole(string line) => console?.WriteLine(line);

    private void HandleCheatKeyPress(ConsoleKeyInfo keyInfo)
    {
        Cheats.ProcessInput(keyInfo, gameWindow.Game);
    }

    private void OnAfterInit()
    {
        RunOnUiThread(() =>
        {
            /*Window.DecorView.SystemUiVisibility = (StatusBarVisibility)(
				SystemUiFlags.LayoutStable |
				SystemUiFlags.LayoutHideNavigation |
				SystemUiFlags.LayoutFullscreen |
				SystemUiFlags.HideNavigation |
				SystemUiFlags.Fullscreen |
				SystemUiFlags.ImmersiveSticky);*/

            imm = (InputMethodManager)GetSystemService(InputMethodService);

            hiddenEditText = new(this);
            hiddenEditText.LayoutParameters = new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            hiddenEditText.Text = "";
            hiddenEditText.SetBackgroundColor(Android.Graphics.Color.Transparent);
            hiddenEditText.SetTextColor(Android.Graphics.Color.Transparent);
            hiddenEditText.Visibility = ViewStates.Invisible;
            hiddenEditText.Focusable = false;
            hiddenEditText.FocusableInTouchMode = false;
            hiddenEditText.Clickable = false;
            hiddenEditText.LongClickable = false;
            hiddenEditText.CustomSelectionActionModeCallback = new NoTextSelection();

            hiddenEditText.SetOnEditorActionListener(new EditorActionListener((v, actionId, e) =>
            {
                if (actionId == ImeAction.Done || actionId == ImeAction.Next || actionId == ImeAction.Send)
                {
                    HideKeyboard();
                    gameWindow.OnKeyDown(Key.Return);
                    return true;
                }

                return false;
            }));

            hiddenEditText.AfterTextChanged += (sender, e) =>
            {
                string inputText = hiddenEditText.Text;

                if (inputText == lastInputText)
                    return;

                int i;

                for (i = 0; i < inputText.Length; i++)
                {
                    if (i >= lastInputText.Length || inputText[i] != lastInputText[i])
                        break;
                }

                // i is now at the end of the same start of the input.

                // If i equals last input length, some chars were added -> add them
                if (i == lastInputText.Length)
                {
                    for (; i < inputText.Length; i++)
                        gameWindow.OnKeyChar(inputText[i]);
                }
                // If i equals current input length, some chars were removed -> remove them
                else if (i == inputText.Length)
                {
                    for (; i < lastInputText.Length; i++)
                        gameWindow.OnKeyDown(Key.Backspace);
                }
                // Otherwise they differ
                else
                {
                    // First remove everything remaining from last input
                    int j = i;
                    for (; i < lastInputText.Length; i++)
                        gameWindow.OnKeyDown(Key.Backspace);
                    // Then add everything from new input
                    for (; j < inputText.Length; j++)
                        gameWindow.OnKeyChar(inputText[j]);
                }

                lastInputText = inputText;
            };

            var sdlViewGroup = FindViewById<ViewGroup>(Android.Resource.Id.Content);

            sdlViewGroup.AddView(hiddenEditText);
        });
    }

    private class NoTextSelection : Java.Lang.Object, ActionMode.ICallback
    {
        public bool OnActionItemClicked(ActionMode mode, IMenuItem item) => false;
        public bool OnCreateActionMode(ActionMode mode, IMenu menu) => false;
        public bool OnPrepareActionMode(ActionMode mode, IMenu menu) => false;
        public void OnDestroyActionMode(ActionMode mode) { }
    }

    protected override void OnRun()
    {
        FileProvider.Initialize(this);

        //appDataDir = ApplicationContext!.FilesDir!.AbsolutePath;

        var configuration = LoadConfig();
        configuration.SaveRequested += () => SaveConfig(configuration);

        try
        {
            var musicManagerFactory = () =>
            {
                musicManager = new MusicManager(configuration.Music, configuration.FirstStart);
                return musicManager;
            };

            gameWindow.Closed += () =>
            {
                // Finally won't be called if we kill the process. ;)
                SaveConfig(configuration);
                FinishAndRemoveTask();
                Process.KillProcess(Process.MyPid());
            };
            gameWindow.Run(configuration, musicManagerFactory, NameResetHandler, OnAfterInit);
        }
        catch (Exception ex)
        {
            PrintException(ex);
        }
        finally
        {
            SaveConfig(configuration);
        }
    }

    static Configuration LoadConfig()
    {
        return Configuration.Load(new Configuration { FirstStart = true });
    }

    static void SaveConfig(Configuration configuration)
    {
        try
        {
            configuration.Save();
        }
        catch
        {
            Android.Util.Log.Error("Ambermoon", "Unable to save configuration.");
        }
    }

    void ShowError(string message) => ShowMessage("Error", message);

    void ShowMessage(string title, string message)
    {
        FirebaseCrashlytics.Instance.Log(message);

        Android.Util.Log.Error("Ambermoon", $"[{title}] {message}");

        RunOnUiThread(() =>
        {
            new AlertDialog.Builder(this)
            .SetTitle(title)
            .SetMessage(message)
            .SetPositiveButton("OK", (sender, e) => { })
            .Show();
        });
    }

    static void CurrentDomain_UnhandledException(MainActivity sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            sender.PrintException(ex);
        else
            sender.ShowError(e.ExceptionObject?.ToString() ?? "Unhandled exception without exception object");
    }

    void PrintException(Exception exception)
    {
        var initialException = exception;
        string message = exception.Message;

        if (exception.InnerException != null)
        {
            message += System.Environment.NewLine + exception.InnerException.Message;
            exception = exception.InnerException;
        }

        var stackTrace = initialException.StackTrace;

        if (stackTrace is not null)
            message += System.Environment.NewLine + stackTrace;

        var androidException = Java.Lang.Throwable.FromException(new JavaException(message, initialException));
        FirebaseCrashlytics.Instance.RecordException(androidException);

        ShowError(message);
    }

    public bool OnDown(MotionEvent e)
    {
        longPressHandler.RemoveCallbacksAndMessages(null);
        accumulatedScrollX = 0;
        accumulatedScrollY = 0;

        if (e.PointerCount == 1)
        {
            var initialEvent = MotionEvent.Obtain(e);

            longPressHandler.PostDelayed(() =>
            {
                var position = ToSurfacePosition(initialEvent);
                initialEvent.Recycle();
                gameWindow.OnLongPress(position);
            }, LongPressDelay);

            return true;
        }

        return false;
    }

    public bool OnFling(MotionEvent e1, MotionEvent e2, float velocityX, float velocityY)
    {
        // TODO
        return false;
    }

    public void OnLongPress(MotionEvent e)
    {
        // ignore this, we use our custom long press handler!
    }

    private const int SCROLL_DELAY = 100; // 100 ms
    private double lastScrollTime = 0;
    private float accumulatedScrollX = 0;
    private float accumulatedScrollY = 0;

    public bool OnScroll(MotionEvent e1, MotionEvent e2, float distanceX, float distanceY)
    {
        longPressHandler.RemoveCallbacksAndMessages(null);

        var now = DateTime.Now.TimeOfDay.TotalMilliseconds;

        // the distances are only those since the last scroll event (a few pixels),
        // so they are accumulated until a scroll step is triggered
        accumulatedScrollX += distanceX;
        accumulatedScrollY += distanceY;

        if (now - lastScrollTime < SCROLL_DELAY)
            return true;

        // scroll distance should be 10 virtual pixels minimum
        // (distances are given in view pixels, so use the view size)
        var surfaceView = GetSdlSurfaceView();
        int viewWidth = surfaceView?.Width > 0 ? surfaceView.Width : gameWindow.Width;
        int viewHeight = surfaceView?.Height > 0 ? surfaceView.Height : gameWindow.Height;
        float widthThreshold = 10.0f * viewWidth / Global.VirtualScreenWidth;
        float heightThreshold = 10.0f * viewHeight / Global.VirtualScreenHeight;
        distanceX = Math.Abs(accumulatedScrollX) < widthThreshold ? 0 : accumulatedScrollX;
        distanceY = Math.Abs(accumulatedScrollY) < heightThreshold ? 0 : accumulatedScrollY;
        if (distanceX == 0 && distanceY == 0)
            return true;
        accumulatedScrollX = 0;
        accumulatedScrollY = 0;
        var position = ToSurfacePosition(e2);
        gameWindow.OnMouseScroll(position, Math.Sign(distanceY), Math.Sign(distanceX));

        lastScrollTime = now;

        return true;
    }

    public void OnShowPress(MotionEvent e)
    {
        // TODO
    }

    public bool OnSingleTapUp(MotionEvent e)
    {
        longPressHandler.RemoveCallbacksAndMessages(null);

        if (e.PointerCount == 1)
        {
            var position = ToSurfacePosition(e);

            if (!gameWindow.OnTap(position))
            {
                gameWindow.OnMouseDown(position, MouseButtons.Left);
                gameWindow.OnMouseUp(position, MouseButtons.Left);
            }

            return true;
        }

        return false;
    }

    private static SurfaceView FindSurfaceView(View view)
    {
        if (view is SurfaceView surfaceView)
            return surfaceView;

        if (view is ViewGroup group)
        {
            for (int i = 0; i < group.ChildCount; i++)
            {
                var result = FindSurfaceView(group.GetChildAt(i));

                if (result != null)
                    return result;
            }
        }

        return null;
    }

    private SurfaceView GetSdlSurfaceView()
    {
        if (sdlSurfaceView == null || !sdlSurfaceView.IsAttachedToWindow)
            sdlSurfaceView = FindSurfaceView(Window?.DecorView);

        return sdlSurfaceView;
    }

    /// <summary>
    /// Touch events are given in view pixels relative to the activity window.
    /// The game expects positions inside the SDL window, which uses the size of
    /// the rendering surface. On some devices (e.g. Samsung devices with the
    /// Game Optimizing Service or Android game mode downscaling) the surface has
    /// a lower resolution than the view and is upscaled by the system. Moreover
    /// the surface view might not start at the window origin. So we convert the
    /// positions here.
    /// </summary>
    internal Position ToSurfacePosition(float x, float y)
    {
        var surfaceView = GetSdlSurfaceView();

        if (surfaceView != null && surfaceView.Width > 0 && surfaceView.Height > 0)
        {
            surfaceView.GetLocationInWindow(surfaceViewLocation);
            x -= surfaceViewLocation[0];
            y -= surfaceViewLocation[1];

            if (gameWindow != null && gameWindow.TryGetSurfaceSize(out int surfaceWidth, out int surfaceHeight))
            {
                x *= (float)surfaceWidth / surfaceView.Width;
                y *= (float)surfaceHeight / surfaceView.Height;
            }
        }

        return new Position(Util.Round(x), Util.Round(y));
    }

    private Position ToSurfacePosition(MotionEvent e)
    {
        var coords = new MotionEvent.PointerCoords();
        e.GetPointerCoords(0, coords);
        return ToSurfacePosition(coords.X, coords.Y);
    }

    private void HandleTouchMove(float x, float y)
    {
        var position = ToSurfacePosition(x, y);
        gameWindow.OnFingerMoveTo(position);
    }

    private void HandleTouchDown(float x, float y)
    {
        var position = ToSurfacePosition(x, y);
        gameWindow.OnFingerDown(position);
    }

    private void HandleTouchUp(float x, float y)
    {
        var position = ToSurfacePosition(x, y);
        gameWindow.OnFingerUp(position);
    }

    protected override void OnPause()
    {
        base.OnPause();
        gameWindow.State = GameWindow.ActivityState.Paused;
    }

    protected override void OnStop()
    {
        base.OnStop();
        gameWindow.State = GameWindow.ActivityState.Stopped;
    }

    protected override void OnResume()
    {
        base.OnResume();
        gameWindow.State = GameWindow.ActivityState.Active;
    }
}