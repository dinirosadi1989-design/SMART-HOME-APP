using System;
using Android.App;
using Android.Content.PM;
using Android.Content.Res;
using Android.Util;

namespace SMART_HOME.Mobile;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    SupportsPictureInPicture = true,
    ResizeableActivity = true,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    public static Action<string>? ExecuteJsOnWebView;

    public void EnterSmartHomePip()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            try
            {
                var builder = new PictureInPictureParams.Builder();
                builder.SetAspectRatio(new Rational(16, 9));
                EnterPictureInPictureMode(builder.Build());
            }
            catch { }
        }
    }

    public override void OnPictureInPictureModeChanged(bool isInPictureInPictureMode, Configuration newConfig)
    {
        base.OnPictureInPictureModeChanged(isInPictureInPictureMode, newConfig);

        string js = $"if(window.setAndroidPipMode) window.setAndroidPipMode({(isInPictureInPictureMode ? "true" : "false")});";
        ExecuteJsOnWebView?.Invoke(js);
    }
}