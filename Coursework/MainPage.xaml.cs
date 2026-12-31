namespace Coursework;

public partial class MainPage : ContentPage
{
	public MainPage()
	{
		InitializeComponent();
#if WINDOWS
		blazorWebView.BlazorWebViewInitialized += (_, args) =>
		{
			var settings = args.WebView.CoreWebView2.Settings;
			settings.IsPasswordAutosaveEnabled = false;
			settings.IsGeneralAutofillEnabled = false;
		};
#endif
	}
}
