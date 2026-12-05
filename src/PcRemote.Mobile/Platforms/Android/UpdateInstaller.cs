using Android.App;
using Android.Content;
using Android.OS;

namespace PcRemote.Mobile;

/// <summary>Partage l'apk téléchargée avec l'installateur Android (dossier cache/updates uniquement).</summary>
[ContentProvider(["fr.pcremote.app.updates"], Name = "fr.pcremote.app.UpdateFileProvider", Exported = false, GrantUriPermissions = true)]
[MetaData("android.support.FILE_PROVIDER_PATHS", Resource = "@xml/update_paths")]
public class UpdateFileProvider : AndroidX.Core.Content.FileProvider
{
}

/// <summary>Lance l'installation d'une apk de mise à jour.</summary>
public static class UpdateInstaller
{
	/// <summary>Android demande une autorisation (une seule fois) pour qu'une app puisse en installer une autre.</summary>
	public static bool CanInstall =>
		Build.VERSION.SdkInt < BuildVersionCodes.O || Platform.AppContext.PackageManager!.CanRequestPackageInstalls();

	/// <summary>Ouvre le réglage Android « Installer des applis inconnues » pour PC Remote.</summary>
	public static void OpenInstallPermissionSettings()
	{
		var context = Platform.AppContext;
		var intent = new Intent(Android.Provider.Settings.ActionManageUnknownAppSources,
			Android.Net.Uri.Parse("package:" + context.PackageName));
		intent.AddFlags(ActivityFlags.NewTask);
		context.StartActivity(intent);
	}

	/// <summary>Ouvre l'installateur Android sur l'apk téléchargée.</summary>
	public static void Install(string apkPath)
	{
		var context = Platform.AppContext;
		var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(context, "fr.pcremote.app.updates", new Java.IO.File(apkPath));
		var intent = new Intent(Intent.ActionView);
		intent.SetDataAndType(uri, "application/vnd.android.package-archive");
		intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.NewTask);
		context.StartActivity(intent);
	}
}
