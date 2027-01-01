using System.Globalization;

static class Ui
{
    public static bool French => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr";
    public static string Pick(string french, string english) => French ? french : english;
}
