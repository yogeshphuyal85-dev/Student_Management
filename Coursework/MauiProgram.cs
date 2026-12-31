using Microsoft.Extensions.Logging;
using Coursework.Data;

namespace Coursework;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
			});

		builder.Services.AddMauiBlazorWebView();
		builder.Services.AddSingleton(_ => new DatabaseConnectionFactory(DatabasePath()));
		builder.Services.AddSingleton<DatabaseInitializer>();
		builder.Services.AddSingleton<TeacherSession>();
		builder.Services.AddSingleton<GroupService>();
		builder.Services.AddSingleton<StudentService>();
		builder.Services.AddSingleton<SubjectService>();

#if DEBUG
		builder.Services.AddBlazorWebViewDeveloperTools();
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}

	private static string DatabasePath()
	{
#if DEBUG
		// Explicit, disposable profile for Windows walkthroughs only.
		var profile = Environment.GetEnvironmentVariable("COURSEWORK_TEST_PROFILE");
		if (profile != null)
			return Path.Combine(Path.GetTempPath(), "Coursework-" + Guid.Parse(profile).ToString("N"), "grades.db3");
#endif
		return Path.Combine(FileSystem.Current.AppDataDirectory, "grades.db3");
	}
}
