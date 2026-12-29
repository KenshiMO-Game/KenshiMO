using System.Globalization;
using Meitou.Localisation;

namespace Meitou.Tests.Localisation;

public class ServerTextsTests
{
    static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    static ServerTexts.Table Table()
    {
        var table = new ServerTexts.Table(Spanish, CultureInfo.InvariantCulture);
        table.Add("Placas de Hierro", "Iron Plates");
        table.Add("Alquilas {1} por c.{2,num}.", "You rent {1} for c.{2,num}.");
        table.Add("Hola /YOURNAME/, estás cansad/OA/.", "Hello /YOURNAME/, /HE/ looks tired.");
        table.Add("{1}: {2}", "{1} = {2}");
        foreach (var (spanish, english) in ServerTexts.OwnMessages()) table.Add(spanish, english, Spanish);
        table.Words = new Dictionary<string, string> { ["HE"] = "he" };
        return table;
    }

    [Theory]
    [InlineData("Placas de Hierro", "Iron Plates")]
    [InlineData("Alquilas Placas de Hierro por c.13.564.", "You rent Iron Plates for c.13,564.")]
    [InlineData("Hola Harp, estás cansada.", "Hello Harp, he looks tired.")]
    [InlineData("algo que nadie conoce", "algo que nadie conoce")]
    [InlineData("a: b", "a: b")]
    [InlineData("", "")]
    public void Tells_a_server_text_in_the_players_language(string text, string told) => Assert.Equal(told, Table().Of(text));

    [Theory]
    [InlineData("Compras Placas de Hierro x3 por 1.450 cats. El resto no cabe.", "You buy Iron Plates x3 for 1,450 cats. There is no room for the rest.")]
    [InlineData("Compras Placas de Hierro por 76 cats.", "You buy Iron Plates for 76 cats.")]
    [InlineData("Pones a la venta Placas de Hierro x3 en The Hub, a 150 cats cada uno.", "You put up Iron Plates x3 for sale in The Hub, at 150 cats each.")]
    [InlineData("Hay mercado en The Hub (1 a la venta), Squin (0 a la venta).", "There is a market in The Hub (1 for sale), Squin (0 for sale).")]
    [InlineData("The Hub, quedan 7 días", "The Hub, 7 days left")]
    [InlineData("✓ Minero: minar y trabajo manual. Podrás dejarlo en 7 días", "✓ Miner: mining and manual work. You can leave it in 7 days")]
    [InlineData("Se busca a Rival: 500 cats. Visto en Squin hace 3 min. Entrégalo vivo en una comisaría.",
        "Rival is wanted: 500 cats. Seen in Squin 3 min ago. Hand them in alive at a police station.")]
    [InlineData("Has matado a uno de los tuyos. Reino Shek: relación -5, recompensa por ti 500 cats.",
        "You killed one of your own. Shek Kingdom: relation -5, bounty on you 500 cats.")]
    public void Tells_KenshiMOs_own_texts_in_English(string text, string told) => Assert.Equal(told, Table().Of(text));

    [Fact]
    public void Own_texts_use_the_same_holes_in_both_languages()
    {
        foreach (var (spanish, english) in ServerTexts.OwnMessages())
            Assert.Equal(Holes(spanish), Holes(english));

        static string[] Holes(string text) => [.. System.Text.RegularExpressions.Regex.Matches(text, @"\{[^}]*\}").Select(m => m.Value).Order()];
    }
}
