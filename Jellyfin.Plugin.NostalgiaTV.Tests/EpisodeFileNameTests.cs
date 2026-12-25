using Jellyfin.Plugin.NostalgiaTV.Library;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.NostalgiaTV.Tests;

public class EpisodeFileNameTests
{
    [Theory]
    [InlineData("SpongeBob.SquarePants.S01E01.Help.Wanted._.Reef.Blowers._.Tea.at.the.Treedome.1080p.PMTP.WEB-DL.AAC2.0.x264-byx10", 1, "Help Wanted|Reef Blowers|Tea at the Treedome")]
    [InlineData("SpongeBob.SquarePants.S01E10.Culture.Shock._.F.U.N..1080p.PMTP.WEB-DL.AAC2.0.x264-byx10", 10, "Culture Shock|F.U.N.")]
    [InlineData("SpongeBob.SquarePants.S01E13.Scaredy.Pants._.I.Was.a.Teenage.Gary.1080p.PMTP.WEB-DL.AAC2.0.x264-byx10", 13, "Scaredy Pants|I Was a Teenage Gary")]
    [InlineData("SpongeBob.SquarePants.S01E14.SpongeBob.129._.Karate.Choppers.1080p.PMTP.WEB-DL.AAC2.0.x264-byx10", 14, "SpongeBob 129|Karate Choppers")]
    [InlineData("SpongeBob.SquarePants.S01E20.Hooky._.Mermaid.Man.II.1080p.PMTP.WEB-DL.AAC2.0.x264-byx10", 20, "Hooky|Mermaid Man II")]
    [InlineData("Kenan y Kel - S01E01 - Un tornillo en el atun", 1, "Un tornillo en el atun")]
    [InlineData("Episodio  1x02 - La casa de Bloo (Parte 2)", 2, "La casa de Bloo (Parte 2)")]
    [InlineData("Episodio  1x10 - Mi Amigo Rojo , El Concurso", 10, "Mi Amigo Rojo|El Concurso")]
    [InlineData("01 El Gran Problema - El Video Juego", 1, "El Gran Problema|El Video Juego")]
    [InlineData("04 Tim, El Invisible - Esa Vieja Magia", 4, "Tim, El Invisible|Esa Vieja Magia")]
    [InlineData("11 El Dia De Las Bromas - Déja-vu", 11, "El Dia De Las Bromas|Déja-vu")]
    [InlineData("07-08-09 ¡Abra Catástrofe!", 7, "¡Abra Catástrofe!")]
    [InlineData("04 Blonda Se Divierte - 5 Dias De F.l.a.r.g", 4, "Blonda Se Divierte|5 Dias De F.l.a.r.g")]
    [InlineData("07 Navidad Todos Los Días", 7, "Navidad Todos Los Días")]
    [InlineData("The Simpsons (1989) - S01E01 - Especial de Navidad (1)", 1, "Especial de Navidad (1)")]
    [InlineData("Serie - S02E03 - Los Simpson - Piloto - Parte 2 [Latino] 1080p", 3, "Piloto - Parte 2")]
    [InlineData("Bob_Esponja_S01E04_Vecinos_nauticos", 4, "Vecinos nauticos")]
    public void Titles_are_read_from_the_file_name(string name, int number, string titles)
    {
        var file = EpisodeFileName.Parse(name, "Los Simpson")!;

        Assert.Equal((number, (char?)null), (file.Number, file.Part));
        Assert.Equal(titles.Split('|'), file.Titles);
    }

    [Theory]
    [InlineData("Bob Esponja S01E02A - Burbujas", 2, 'A', "Burbujas")]
    [InlineData("Bob.Esponja.S01E02b.1080p.WEB-DL", 2, 'B', "")]
    [InlineData("1x03B Plankton", 3, 'B', "Plankton")]
    [InlineData("1A", 1, 'A', "")]
    [InlineData("2B - Pantalones rotos", 2, 'B', "Pantalones rotos")]
    [InlineData("Bob Esponja 12a", 12, 'A', "")]
    public void The_letter_tells_which_part_it_is(string name, int number, char part, string title)
    {
        var file = EpisodeFileName.Parse(name)!;

        Assert.Equal((number, (char?)part), (file.Number, file.Part));
        Assert.Equal(title, string.Join('|', file.Titles));
    }

    [Theory]
    [InlineData("Pelicula de Bob Esponja")]
    [InlineData("Vitamina D 1080p")]
    [InlineData("2004 Especial")]
    public void Other_names_say_nothing(string name) => Assert.Null(EpisodeFileName.Parse(name));

    [Theory]
    [InlineData("S01E02 - Bubblestand _ Ripped Pants", "Bubblestand", "Bubblestand / Ripped Pants")]
    [InlineData("S01E02 - Bubblestand _ Ripped Pants", "Burbujas / Pantalones rotos", "Burbujas / Pantalones rotos")] // The library has it in its language.
    [InlineData("S01E02 - Bubblestand _ Ripped Pants", "S01E02 - Bubblestand _ Ripped Pants", "Bubblestand / Ripped Pants")]
    [InlineData("S01E02 - La bomba", "The Bomb", "The Bomb")]
    [InlineData("S01E02 - La bomba", "S01E02 - La bomba", "La bomba")]
    [InlineData("S01E02 - La bomba", "Episodio 2", "La bomba")]
    [InlineData("S01E02A", "Burbujas / Pantalones rotos", "Burbujas (A)")]
    [InlineData("S01E02B", "Burbujas / Pantalones rotos", "Pantalones rotos (B)")]
    [InlineData("S01E02B - Ripped Pants", "Burbujas", "Ripped Pants (B)")]
    [InlineData("S01E02B", "Burbujas", "Burbujas (B)")]
    [InlineData("S01E02B", "S01E02B", "Episodio 2 (B)")]
    public void The_title_is_completed_only_when_something_is_missing(string fileName, string current, string expected)
    {
        var file = EpisodeFileName.Parse(fileName)!;

        Assert.Equal(expected, file.Improve(current, fileName));
        Assert.Equal(expected, file.Improve(expected, fileName));
    }

    [Fact]
    public void Halves_keep_their_order_and_a_missing_number_is_filled()
    {
        static Episode Half(string file, int? number) => new() { Name = "Burbujas", Path = $"/tv/Bob/Temporada 1/{file}.mkv", ParentIndexNumber = 1, IndexNumber = number };

        var first = EpisodeTitleProvider.ChangesFor(Half("2A - Zeta", null));
        var second = EpisodeTitleProvider.ChangesFor(Half("2B - Alfa", 2));

        Assert.Equal(("Zeta (A)", 2), (first.Name, first.Number));
        Assert.Equal(("Alfa (B)", null), (second.Name, second.Number));
        Assert.True(string.CompareOrdinal(first.SortName, second.SortName) < 0);
        var locked = Half("2B - Alfa", 2);
        locked.LockedFields = [MetadataField.Name];
        Assert.Null(EpisodeTitleProvider.ChangesFor(locked).Name);
        Assert.False(EpisodeTitleProvider.ChangesFor(Half("S01E02 - Burbujas", 2)).Any);
    }

    [Fact]
    public void Files_get_the_numbers_their_stories_have_online()
    {
        string[] english = ["Help Wanted", "Reef Blowers", "Tea at the Treedome", "Bubblestand", "Ripped Pants", "Jellyfishing", "Plankton!", "SB-129", "Karate Choppers", "Suds", "Sleepy Time"];
        IReadOnlyList<IReadOnlyList<string>> catalog = [.. english.Select(title => (IReadOnlyList<string>)["En otro idioma", title])];
        string[] names = ["S01E01 Help Wanted _ Reef Blowers _ Tea at the Treedome", "S01E02 Bubblestand _ Ripped Pants", "S01E03 Medusas _ Otro", "S01E04 SpongeBob 129 _ Karate Choppers", "S01E05 Sleepy Time _ Suds"];

        Assert.Equal([(1, 3), (4, 5), (6, 7), (8, 9), (10, 11)], Align(names, catalog)!);
        Assert.Equal([(4, 5), (10, 11)], Align([names[1], names[4]], catalog)!); // Known titles do not need the other files.
        Assert.Equal([(1, 3), (12, 12), (10, 11)], Align([names[0], names[2], names[4]], catalog)!); // The unknown one could be in either of two places.
        Assert.Null(Align([names[0], names[2], "S01E04 Otro _ Mas"], catalog)); // Too many unknown ones.
        Assert.Equal([(4, 4), (5, 5)], Align(["2A Bubblestand", "2B Ripped Pants"], catalog)!);
    }

    [Fact]
    public void Files_in_another_order_and_with_typos_find_their_place()
    {
        // The fifth season of The Fairly OddParents, as it circulates in Latin America and as TMDB has it.
        IReadOnlyList<IReadOnlyList<string>> catalog =
        [
            ["Nega-Timmy", "Nega-Timmy"],
            ["Amor a primera altura", "Love at First Height"],
            ["No mientas, Cosmo", "Truth or Cosmoquences"],
            ["El escuadrón de las algas marinas", "Beach Bummed"],
            ["¡Postres y nada más!", "Just Desserts"],
            ["Tutú, una magia no tan negra", "You Doo!"],
            ["Gatoman vs. Barbilla Roja", "Catman Meets The Crimson Chin"],
            ["Norm está de vuelta", "Back To Norm"],
            ["El mago enmascarado", "The Masked Magician"],
            ["El gran golpe", "The Big Bash"],
            ["Blonda se divierte", "Blondas Have More Fun"],
            ["Cinco días de F.L.A.R.G.", "Five Days Of Flarg"],
            ["Vuelve a ser niño, hombre", "Go Young, West Man"],
            ["¡El deseo de cumpleaños!", "Birthday Wish"],
            ["La casa de horror de Timmy en 2-D", "Timmy's 2-D House of Horror"],
            ["Una vida deseosa", "It's A Wishful Life"],
            ["Escape de la isla de los deseos deshechos", "Escape From Unwish Island"],
            ["El plan de las glándulas", "The Grand Plan"],
            ["Alguien molesta en el castillo", "Hassle in the Castle"],
            ["Remy Cajallena vuelve A las andadas", "Remy Rides Again"],
            ["Basura parlanchina", "Talkin' Trash"],
            ["Timmy TV", "Timmy TV"],
            ["Día de Mudanzas", "Mooooving Day"],
            ["Secreto de Familia", "Big Wanda"],
            ["Mi Hermano Mayor", "Oh, Brother"],
            ["¿Qué Diferencia Hay?", "What's the Difference?"],
            ["Un Ataque de Inteligencia", "Smart Attack"],
            ["La Academia del Ocio", "Operation FUN"],
            ["En el Mar la Vida Es Mas Sabrosa", "Something's Fishy"],
            ["Presto Cambio", "Presto Change-O"],
            ["Los Viejos Buenos Tiempos", "The Good Ol' Days"],
            ["Futuro Perdido", "Future Lost"],
            ["Timmy el Bárbaro", "Timmy The Barbarian"],
            ["Más Vale Malo Conocido", "No Substitute for Crazy"]
        ];
        (string Name, int First, int Last)[] files =
        [
            ("01 Nega-timmy - Amor A Primera Altura", 1, 2),
            ("02 Tutu, Una Magia No Tan Negra - Postres Y Nada Mas", 5, 6),
            ("03 Vuelve a Ser Niño, Hombre - Deseo De Cumpleaños", 13, 14),
            ("04 Blonda Se Divierte - 5 Dias De F.l.a.r.g", 11, 12),
            ("05 La Casa Del Horror De Timmy En 2-d - Una Vida Deseosa", 15, 16),
            ("06 Escape De La Isla De Los Deseos Desechos - El Plan De Las Glándulas", 17, 18),
            ("07 Norm Esta De Vuelta - Dientes Para Dos", 8, 8), // The second story is in another season.
            ("08 Alguien Molesta En El Castillo - Remy Cajallena Vuelve A Las Andadas", 19, 20),
            ("09 Basura Parlanchina - Timmy TV", 21, 22),
            ("10 El Mago Enmascarado - El Gran Golpe", 9, 10),
            ("11 Crash Nebula", 35, 35),
            ("12 Dia De Muuudanzas - Secreto De Familia", 23, 24),
            ("13 Mi Hermano Mayor - ¿Qué Diferencia Hay", 25, 26),
            ("14 Un Ataque De Inteligencia - La Academia Del Ocio", 27, 28),
            ("15 En El Mar, La Vida Es Mas Sabrosa - Presto Cambio", 29, 30),
            ("16 Los Viejos Buenos Tiempos - Futuro Perdido", 31, 32),
            ("17 La Hora Del Poder De Jimmy y Timmy 2 - Cuando Los Genios Chocan", 36, 36),
            ("18 Timmy El Bárbaro - Mas Vale Malo Conocido", 33, 34),
            ("19-20 Idolo Mágico", 37, 37),
            ("21 La Hora Del Poder De Jimmy y Timmy 3 - Creadores De Monstruos", 38, 38)
        ];

        Assert.Equal(files.Select(file => (file.First, file.Last)), Align([.. files.Select(file => file.Name)], catalog)!);
    }

    [Fact]
    public void A_gap_tells_nothing_when_the_files_have_another_order()
    {
        IReadOnlyList<IReadOnlyList<string>> catalog = [["Cara de bebe"], ["Mister Bien"], ["Un calamar"], ["Reparadores"], ["Dientes para dos"]];

        Assert.Equal([(3, 4), (1, 2), (6, 6)], Align(["01 Un calamar - Reparadores", "02 Cara de bebe - Mister Bien", "03-04 El Musical"], catalog)!);
        Assert.Equal([(1, 2), (3, 4), (5, 5)], Align(["01 Cara de bebe - Mister Bien", "02 Un calamar - Reparadores", "03 Dentadura"], catalog)!);
    }

    [Fact]
    public void Parts_are_never_taken_for_a_typo()
    {
        IReadOnlyList<IReadOnlyList<string>> catalog = [["El gran problema 1"], ["El gran problema 2"], ["Sirenoman y el Chico II"], ["Otra cosa"], ["Y otra mas"]];

        Assert.Null(Align(["01 El gran problema 3 - Nada", "02 Sirenoman y el Chico III - Nada"], catalog));
        Assert.Equal([(1, 1), (2, 2), (4, 5)], Align(["1A El gran problemma 1", "1B El gran problemma 2", "02 Otra cosa - Y otra mas"], catalog)!);
    }

    [Theory]
    [InlineData("05 La Casa Del Horror De Timmy En 2-d", 2, true)]
    [InlineData("05 La Casa Del Horror De Timmy En 2-d", 5, false)]
    [InlineData("05 La Casa Del Horror De Timmy En 2-d", 15, false)]
    public void A_number_inside_the_title_is_not_the_episode(string name, int number, bool expected) =>
        Assert.Equal(expected, EpisodeFileName.Parse(name)!.IsMisread(number));

    [Fact]
    public void Without_any_known_title_the_whole_season_has_to_fit()
    {
        IReadOnlyList<IReadOnlyList<string>> Catalog(int count) => [.. Enumerable.Range(1, count).Select(number => (IReadOnlyList<string>)[$"Title {number}"])];
        string[] names = ["01 El Gran Problema - El Video Juego", "02 Un Peligro - Los Padres", "03 Navidad Todos Los Dias"];

        Assert.Equal([(1, 2), (3, 4), (5, 5)], Align(names, Catalog(5))!);
        Assert.Null(Align(names, Catalog(3))); // Numbered like the files.
        Assert.Null(Align([names[0], names[2]], Catalog(5)));
        Assert.Null(Align(["01 Uno", "02 Dos"], Catalog(4)));
    }

    [Fact]
    public void A_database_numbered_like_the_files_changes_nothing()
    {
        IReadOnlyList<IReadOnlyList<string>> catalog = [["Uno / Dos"], ["Tres / Cuatro"]];

        Assert.Equal([(1, 1), (2, 2)], Align(["S01E01 Uno _ Dos", "S01E02 Tres _ Cuatro"], catalog)!);
        Assert.Null(Align(["1A Uno", "1B Dos"], catalog));
    }

    [Theory]
    [InlineData(" / ", null)]
    [InlineData("Uno. / ", "Uno.")]
    [InlineData("Uno. / Dos.", "Uno. / Dos.")]
    [InlineData(null, null)]
    public void Missing_descriptions_leave_no_slashes(string? overview, string? expected) =>
        Assert.Equal(expected, EpisodeTitleProvider.TidyOverview(overview));

    private static (int, int)[]? Align(string[] names, IReadOnlyList<IReadOnlyList<string>> catalog) =>
        EpisodeAlignment.Align([.. names.Select(name => EpisodeFileName.Parse(name)!)], catalog)?.Select(range => (range.First, range.Last)).ToArray();
}
