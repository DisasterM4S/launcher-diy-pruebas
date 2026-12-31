using System.Globalization;
using PKHeX.Core;

namespace LauncherDIY.Core;

// The numbers of Pokémon Boundless Black 2 that are not those of the National Pokédex or of the main games: the species after the
// fifth generation, some abilities and what it adds to the items. The moves have the usual ones.
internal static class BoundlessNumbers
{
    public const int LastSpecies = 1025;
    private const int FirstSpecies = 687, FirstAbility = 299, FirstOwnAbility = 400, FirstItem = 639, FirstMachine = 1024, LastMachine = 1123;

    // Of each species from 687 on: its national number, how many are female and how fast it levels up, as in the ROM. Nobody: 0.
    private static readonly (ushort National, byte Gender, byte Growth)[] Added = [.. (
        "0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 656,31,3 657,31,3 658,31,3 661,127,3 662,127,3 663,127,3 669,254,0 670,254,0 671,254,0 674,127,0 " +
        "675,127,0 742,127,0 743,127,0 744,127,0 745,127,0 819,127,0 820,127,0 862,127,0 919,127,0 920,127,0 921,127,0 922,127,0 923,127,0 928,127,3 929,127,3 " +
        "930,127,3 980,127,0 690,127,0 691,127,0 751,127,0 752,127,0 767,127,0 768,127,0 833,127,0 834,127,0 846,127,5 847,127,5 938,127,0 939,127,0 960,127,0 " +
        "961,127,0 672,127,0 673,127,0 749,127,0 750,127,0 821,127,3 822,127,3 823,127,3 827,127,4 828,127,4 915,127,0 916,127,0 917,127,1 918,127,1 926,127,3 " +
        "927,127,3 940,127,3 941,127,3 781,255,0 659,127,0 660,127,0 831,127,0 832,127,0 835,127,4 836,127,4 682,127,0 683,127,0 734,127,0 735,127,0 771,127,4 " +
        "965,127,0 966,127,0 684,127,0 685,127,0 837,127,3 838,127,3 839,127,3 702,127,0 731,127,0 732,127,0 733,127,0 736,127,0 737,127,0 738,127,0 843,127,0 " +
        "844,127,0 872,127,0 873,127,0 932,127,3 933,127,3 934,127,3 667,223,3 668,223,3 694,127,0 695,127,0 924,255,4 925,255,4 759,127,0 760,127,0 650,31,3 " +
        "651,31,3 652,31,3 653,31,3 654,31,3 655,31,3 686,127,0 687,127,0 950,127,0 764,191,4 757,31,0 758,254,0 747,127,0 748,127,0 779,127,0 863,127,0 " +
        "852,127,3 853,127,3 878,127,0 879,127,0 848,127,3 849,127,3 935,127,5 936,127,5 937,127,5 957,254,3 958,254,3 959,254,3 904,127,0 753,127,0 754,127,0 " +
        "856,254,5 857,254,5 858,254,5 714,127,0 715,127,0 850,127,0 851,127,0 707,127,4 777,127,0 944,127,3 945,127,3 969,127,3 970,127,3 903,127,3 859,0,0 " +
        "860,0,0 861,0,0 962,127,5 948,127,3 949,127,3 692,127,5 693,127,5 829,127,0 830,127,0 870,255,0 845,127,0 871,127,0 677,127,0 678,127,0 942,127,3 " +
        "943,127,3 755,127,0 756,127,0 778,127,0 704,127,5 705,127,5 706,127,5 876,127,4 968,127,5 703,255,5 769,127,0 946,127,0 840,127,1 664,127,0 665,127,0 " +
        "666,127,0 953,127,4 824,127,0 825,127,0 826,127,0 877,127,0 955,127,3 956,127,3 967,127,3 696,31,0 697,31,0 854,255,0 855,255,0 761,254,3 762,254,3 " +
        "763,254,3 679,127,0 680,127,0 681,127,0 999,255,5 1000,255,5 954,127,4 739,127,0 740,127,0 766,127,5 813,31,3 814,31,3 815,31,3 868,254,0 869,254,0 " +
        "676,127,0 710,127,0 711,127,0 708,127,0 709,127,0 951,127,0 952,127,0 701,127,0 700,31,0 981,127,0 973,127,3 971,127,3 972,127,3 774,255,3 741,191,0 " +
        "931,127,1 776,127,0 884,127,0 775,127,5 885,127,5 886,127,5 887,127,5 963,127,5 964,127,5 746,127,4 977,127,5 978,127,3 782,127,5 783,127,5 784,127,5 " +
        "875,127,5 780,127,0 688,127,0 689,127,0 976,127,4 712,127,0 713,127,0 841,127,1 842,127,1 983,127,0 975,127,3 883,255,5 882,255,5 902,127,0 897,255,5 " +
        "717,255,5 786,255,5 892,31,5 698,31,0 699,31,0 890,255,5 788,255,5 719,255,5 1015,0,5 787,255,5 773,255,5 802,255,5 896,255,5 900,127,0 795,255,5 " +
        "724,31,3 770,127,0 722,31,3 723,31,3 725,31,3 726,31,3 727,31,3 728,31,3 729,31,3 730,31,3 810,31,3 811,31,3 812,31,3 816,31,3 817,31,3 818,31,3 " +
        "906,31,3 907,31,3 908,31,3 909,31,3 910,31,3 911,31,3 912,31,3 913,31,3 914,31,3 716,255,5 791,255,5 792,255,5 888,255,5 889,255,5 998,127,5 " +
        "1007,255,5 1008,255,5 718,255,5 899,127,5 979,127,0 901,127,0 785,255,5 801,255,5 1001,255,5 1003,255,5 1004,255,5 794,255,5 793,255,5 865,127,0 " +
        "1018,127,0 721,255,5 765,127,5 864,191,4 866,127,0 880,255,5 881,255,5 996,127,5 997,127,5 1016,0,5 905,254,5 982,127,0 807,255,5 974,127,3 " +
        "1011,127,1 1013,255,5 1019,127,1 796,255,5 797,255,5 798,255,5 799,255,5 803,255,5 804,255,5 805,255,5 806,255,5 808,255,5 809,255,5 893,255,5 " +
        "898,255,5 947,127,0 1012,255,5 1017,254,5 789,255,5 790,255,5 800,255,5 984,255,5 985,255,5 986,255,5 987,255,5 988,255,5 989,255,5 1005,255,5 " +
        "1009,255,5 1020,255,5 1021,255,5 720,255,5 772,255,5 867,127,0 874,127,5 891,31,5 894,255,5 895,255,5 990,255,5 991,255,5 992,255,5 993,255,5 " +
        "994,255,5 995,255,5 1002,255,5 1006,255,5 1010,255,5 1014,0,5 1022,255,5 1023,255,5 1024,127,5 1025,255,5").Split(' ').Select(one => one.Split(',').Select(number => int.Parse(number, CultureInfo.InvariantCulture)).ToArray())
        .Select(one => one.Length == 3 ? ((ushort)one[0], (byte)one[1], (byte)one[2]) : default)];

    // Those of the ninth generation, in its own order, and the ones that only this game has.
    private static readonly int[] Abilities = [300, 306, 299, 305, 0, 307, 308, 309, 310, 311, 312, 315, 318, 313, 316, 319];
    private static readonly string[] OwnAbilities = ["Canopy", "Deadeye", "Boiler", "Quicksand", "Stun Shock", "One Blow", "Rapid Flow", "Soul Engine", "Underdog", "Molten Core", "Thunder Fist", "Storm Commander", "Nihil Core", "Endless Nightmare"];

    // National numbers of its items from 639 on; those that no other game has, by their name.
    private static readonly int[] Items = [.. (
        "656 657 658 659 660 661 662 663 664 665 666 667 668 669 670 671 672 673 674 675 676 677 678 679 680 681 682 683 684 685 752 753 754 755 756 757 758 " +
        "759 760 761 762 763 764 767 768 769 770 2559 2560 2561 2562 2563 2564 2565 2566 2567 2568 2569 2570 2571 2572 2573 2574 2575 2576 2577 2578 2579 2580 " +
        "2581 2582 2583 2584 2585 2586 2587 2635 2636 2637 2638 2639 2640 2641 2642 2643 2644 2645 2646 2647 2648 2649 2650 1611 647 646 1117 1116 2402 2482 " +
        "2344 1861 849 1692 1880 1691 1253 0 1109 2137 0 1231 1232 1233 1234 1235 1236 1237 1238 1239 1240 1241 1242 1243 1244 1245 1246 1247 1248 1249 1250 " +
        "1251 645 1606 1777 1778 1103 1104 2407 2408 2406 2405 765 904 905 906 907 908 909 910 911 912 913 914 915 916 917 918 919 920 644 943 944 943 944 879 " +
        "0 0 853 854 855 856 1858 795 796 640 1120 639 650 1582 1592 881 882 883 884 2479 1883 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 " +
        "0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 923").Split(' ').Select(number => int.Parse(number, CultureInfo.InvariantCulture))];
    private static readonly Dictionary<int, string> OwnItems = new()
    {
        [745] = "Unremarkable Cup", [748] = "Darkness Scroll", [804] = "Reins of Unity", [805] = "Reins of Unity", [850] = "Pikachunite G",
        [851] = "Machampite G", [852] = "Snorlaxite G", [853] = "Eeveeite G", [854] = "Charizardite G", [855] = "Butterfreeite G",
        [856] = "Venusaurite G", [857] = "Blastoisinite G", [858] = "Meowthite G", [859] = "Gengarite G", [860] = "Kinglerite G",
        [861] = "Laprasite G", [862] = "Garbodorite G", [863] = "Melmetalite G", [864] = "Rillaboomite G", [865] = "Cinderacite G",
        [866] = "Inteleonite G", [867] = "Corviknightite G", [868] = "Orbeetlite G", [869] = "Drednawite G", [870] = "Coalossalite G",
        [871] = "Sandacondite G", [872] = "Hatterenite G", [873] = "Duraludonite G", [874] = "Centiskorchite G", [875] = "Grimmsnarlite G",
        [876] = "Copperajite G", [877] = "Toxtricite G", [878] = "Urshifite G", [879] = "Alcremite G", [880] = "Terapagosite",
        [881] = "Rock Star Costume", [882] = "Belle Costume", [883] = "Pop Star Costume", [884] = "Ph.D. Costume", [885] = "Libre Costume",
        [887] = "Inf. Rare Candy", [1000] = "Lumiose Galette", [1001] = "Key Stone", [1002] = "Oak's Letter", [1003] = "Mt. Silver Pass",
        [1004] = "Old Sea Map", [1178] = "HM07",
    };

    private static readonly Dictionary<int, int> Places = Enumerable.Range(0, Added.Length).Where(index => Added[index].National > 0).ToDictionary(index => (int)Added[index].National);

    // 0: it is not a Pokémon.
    public static ushort National(int species) => species is > 0 and <= 649 ? (ushort)species
        : species >= FirstSpecies && species < FirstSpecies + Added.Length ? Added[species - FirstSpecies].National : (ushort)0;

    public static ushort Own(int national) => national <= 649 ? (ushort)national : Places.TryGetValue(national, out var index) ? (ushort)(FirstSpecies + index) : (ushort)0;

    // As PKHeX tells them: 255 has none, 254 is always female, 0 always male.
    public static int Gender(int national) => Places.TryGetValue(national, out var index) ? Added[index].Gender : PersonalTable.B2W2[Math.Min(national, 649)].Gender;

    public static byte Growth(int national) => Places.TryGetValue(national, out var index) ? Added[index].Growth : PersonalTable.B2W2[Math.Min(national, 649)].EXPGrowth;

    // The high byte goes where the sixth generation keeps something that no other game has.
    public static int AbilityOf(PK6 pokemon) => pokemon.Ability | pokemon.Fullness << 8;

    public static string AbilityName(int ability, string language = "es")
    {
        if (ability >= FirstOwnAbility && ability < FirstOwnAbility + OwnAbilities.Length) return OwnAbilities[ability - FirstOwnAbility];
        int number = ability >= FirstAbility && ability < FirstAbility + Abilities.Length ? Abilities[ability - FirstAbility] : ability;
        return number > 0 && GameInfo.GetStrings(language).Ability is var names && number < names.Count && ability < FirstOwnAbility ? names[number] : $"habilidad {ability}";
    }

    // Its number for an item of the main games.
    public static ushort OwnItem(ushort item) => item < FirstItem ? item : (ushort)(FirstItem + Array.IndexOf(Items, item));

    // The ones that the original does not have.
    public static bool IsMachine(int item) => item is >= FirstMachine and <= LastMachine;

    public static string ItemName(int item, string language = "es")
    {
        if (IsMachine(item)) return $"{(language == "es" ? "MT" : "TM")}{item - FirstMachine + 96}";
        if (OwnItems.TryGetValue(item, out var own)) return own;
        int number = item < FirstItem ? item : item < FirstItem + Items.Length ? Items[item - FirstItem] : 0;
        return number > 0 && GameInfo.GetStrings(language).Item is var names && number < names.Count && names[number].Length > 0 ? names[number] : $"objeto {item}";
    }
}
