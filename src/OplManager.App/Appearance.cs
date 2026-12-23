using System.Windows;
using System.Windows.Media;

namespace OplManager.Ui;

/// <summary>Troca a cor de destaque em tempo de execução.</summary>
public static class Appearance
{
    public static readonly string[] Names = { "Azul e roxo", "Azul", "Roxo" };

    public static void Apply(string name)
    {
        var (start, end) = name switch
        {
            "Azul" => ("#2563EB", "#38BDF8"),
            "Roxo" => ("#7C3AED", "#A855F7"),
            _ => ("#3B82F6", "#8B5CF6")
        };
        Application.Current.Resources["Accent"] = new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString(start),
            (Color)ColorConverter.ConvertFromString(end), 45);
    }
}
