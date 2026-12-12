using System;
using System.Globalization;
using TaleWorlds.Localization;

namespace FormationManager
{
    internal static class L
    {
        public static string Blank => Text("{=fm_profile_blank}Blank");
        public static string Unnamed => Text("{=fm_profile_unnamed}Unnamed profile");

        public static string Text(string source, params (string Name, object Value)[] variables)
        {
            var text = new TextObject(source);
            foreach (var (name, value) in variables)
                text.SetTextVariable(name, new TextObject("{=!}" + Convert.ToString(value, CultureInfo.CurrentCulture)));
            return text.ToString();
        }
    }
}
