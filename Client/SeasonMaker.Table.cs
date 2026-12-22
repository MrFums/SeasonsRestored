// Numbers and names only, no game content. Made by tools/make_season_pack.py --maker-table; redo it for a new game version.
using System.Collections.Generic;

namespace SeasonsRestored.Client
{
    internal static partial class SeasonMaker
    {
        private static readonly Dictionary<string, Source> Sources = new Dictionary<string, Source>
        {
            { "camomile01_Impostor Albedo", new Source("sharedassets25.assets.resS", 0L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "ash03_Impostor Albedo", new Source("sharedassets25.assets.resS", 353765696L, 1024, 1024, 25, 9, 1398096, 0xe14b6936c6be0d10UL) },
            { "ash_bush01_Impostor Albedo", new Source("sharedassets25.assets.resS", 355513312L, 512, 512, 25, 8, 349520, 0x67e6fe889f43b1a0UL) },
            { "filbert_dry02 Albedo", new Source("sharedassets25.assets.resS", 355862832L, 512, 512, 25, 8, 349520, 0xf63b70d5133b9e7dUL) },
            { "pine02_big Albedo", new Source("sharedassets25.assets.resS", 356212352L, 512, 1024, 25, 8, 699040, 0x30c44ddeec00c747UL) },
            { "oduvanchik01_Impostor Albedo", new Source("sharedassets25.assets.resS", 356911392L, 512, 512, 25, 8, 349520, 0xa2dc937a7179b21aUL) },
            { "pine04_big Albedo", new Source("sharedassets25.assets.resS", 357959952L, 512, 1024, 25, 8, 699040, 0xb5ff3337a1f4618cUL) },
            { "chamaenerion01_Impostor Albedo", new Source("sharedassets25.assets.resS", 358658992L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "filbert_small05 Albedo", new Source("sharedassets43.assets.resS", 0L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "fern01 Albedo", new Source("sharedassets17.assets.resS", 1048560L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "filbert_small03 Albedo", new Source("sharedassets17.assets.resS", 1747600L, 512, 512, 25, 8, 349520, 0x39af2d169a6cfcf1UL) },
            { "filbert_big03 Albedo", new Source("sharedassets17.assets.resS", 2446640L, 512, 512, 25, 8, 349520, 0x4a5bdd1e5ca752edUL) },
            { "tree02 Albedo", new Source("sharedassets17.assets.resS", 3495200L, 512, 512, 25, 8, 349520, 0x07fa1dc849faf865UL) },
            { "tree03 Albedo", new Source("sharedassets17.assets.resS", 3844720L, 512, 1024, 25, 8, 699040, 0xf6f6630bc08f1f86UL) },
            { "filbert_01_Impostor Albedo", new Source("sharedassets17.assets.resS", 5592320L, 512, 512, 25, 8, 349520, 0xde59726054695427UL) },
            { "plant_wolf02 Albedo", new Source("sharedassets17.assets.resS", 6990400L, 512, 512, 25, 8, 349520, 0xb67a3a0c171377b5UL) },
            { "birch03 Albedo", new Source("sharedassets17.assets.resS", 7339920L, 512, 512, 25, 8, 349520, 0xbd67c5d233cdcacbUL) },
            { "plant_wolf01 Albedo", new Source("sharedassets17.assets.resS", 7689440L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "birch02 Albedo", new Source("sharedassets17.assets.resS", 8738000L, 512, 512, 25, 8, 349520, 0x6860ba0f06285ac7UL) },
            { "brush_dry02_Impostor Albedo", new Source("sharedassets17.assets.resS", 63723536L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "grass_dry3_Impostor Albedo", new Source("sharedassets17.assets.resS", 65471136L, 512, 512, 25, 8, 349520, 0x4a414fb020f6d0a2UL) },
            { "filbert_small01 Albedo", new Source("sharedassets17.assets.resS", 66170176L, 512, 512, 25, 8, 349520, 0xfafa388aaba0ff76UL) },
            { "pine04 Albedo", new Source("sharedassets17.assets.resS", 66519696L, 512, 1024, 25, 8, 699040, 0x934c8411ae5e29a2UL) },
            { "tree01 Albedo", new Source("sharedassets17.assets.resS", 67568256L, 512, 512, 25, 8, 349520, 0xbaa30999ad338b9eUL) },
            { "filbert_dry03_Impostor Albedo", new Source("sharedassets17.assets.resS", 68267296L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "pine02 Albedo", new Source("sharedassets17.assets.resS", 68966336L, 512, 1024, 25, 8, 699040, 0xb148a5b621be5887UL) },
            { "birch01 Albedo", new Source("sharedassets17.assets.resS", 69665376L, 512, 1024, 25, 8, 699040, 0x73ca5266b681f0cdUL) },
            { "filbert_small02 Albedo", new Source("sharedassets17.assets.resS", 70713936L, 512, 512, 25, 8, 349520, 0x043600898fd12f5aUL) },
            { "fern02_Impostor Albedo", new Source("sharedassets17.assets.resS", 71412976L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "pine03 Albedo", new Source("sharedassets17.assets.resS", 71762496L, 512, 512, 25, 8, 349520, 0x1d3417d5c6816de7UL) },
            { "filbert_dry01 Albedo", new Source("sharedassets17.assets.resS", 72461536L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "pine01 Albedo", new Source("sharedassets5.assets.resS", 0L, 512, 512, 25, 8, 349520, 0xfa6e594a0876a06fUL) },
            { "pine05 Albedo", new Source("sharedassets5.assets.resS", 1195496048L, 512, 1024, 25, 8, 699040, 0xd350e98375dcb973UL) },
            { "filbert_big01 Albedo", new Source("sharedassets5.assets.resS", 1196544608L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "grass02 Albedo", new Source("sharedassets5.assets.resS", 1197593168L, 512, 512, 25, 8, 349520, 0xbb9c21201a1204deUL) },
            { "filbert_big02 Albedo", new Source("sharedassets5.assets.resS", 1197942688L, 512, 512, 25, 8, 349520, 0x86acf8cc438b48deUL) },
            { "ash02_Impostor Albedo", new Source("sharedassets19.assets.resS", 0L, 1024, 1024, 25, 9, 1398096, 0x41bb60b670d37894UL) },
            { "ash01_Impostor Albedo", new Source("sharedassets19.assets.resS", 58493488L, 1024, 1024, 25, 9, 1398096, 0xd31d87b5c8cb7effUL) },
            { "privet_hedge_Impostor Albedo", new Source("sharedassets221.assets.resS", 89349584L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "fibert_hedge_02_Impostor Albedo", new Source("sharedassets138.assets.resS", 0L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "pine_branch4_Impostor Albedo", new Source("sharedassets138.assets.resS", 699040L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "pine_branch1_Impostor Albedo", new Source("sharedassets138.assets.resS", 1048560L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "fibert_hedge_01_Impostor Albedo", new Source("sharedassets138.assets.resS", 16471584L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "privet_hedge_2_Impostor Albedo", new Source("sharedassets234.assets.resS", 73314272L, 512, 512, 25, 8, 349520, 0xa6f45416cb39c325UL) },
            { "filbert_medium01_Impostor Albedo", new Source("sharedassets193.assets.resS", 23025232L, 512, 512, 25, 8, 349520, 0x1fdd6468f4e6f78cUL) },
            { "filbert_small04_Impostor Albedo", new Source("sharedassets193.assets.resS", 23724272L, 512, 512, 25, 8, 349520, 0xde59726054695427UL) },
            { "MicroSplatConfig_autumn_diff_tarray", new Source("sharedassets17.assets.resS", 78754528L, 1024, 1024, 12, 11, 16777536, 0xad04850a0bb43101UL) },
            { "MicroSplatConfig_autumn_normSAO_tarray", new Source("sharedassets17.assets.resS", 100775584L, 1024, 1024, 12, 11, 16777536, 0x49fb4407eb3a3377UL) },
            { "MicroSplatConfig_summer_diff_tarray", new Source("sharedassets17.assets.resS", 117553120L, 1024, 1024, 12, 11, 16777536, 0x3267b9f3192823e4UL) },
            { "MicroSplatConfig_summer_normSAO_tarray", new Source("sharedassets17.assets.resS", 134330656L, 1024, 1024, 12, 11, 16777536, 0x879be9a0984c8cdcUL) },
            { "Snow_03_d", new Source("sharedassets8.assets.resS", 201591232L, 2048, 2048, 12, 12, 5592432, 0x81d56403f9c93f2aUL) },
            { "Snow_03_n", new Source("sharedassets8.assets.resS", 2119072L, 2048, 2048, 12, 12, 5592432, 0x43f3035321880946UL) },
            { "Ravine_01_D_autumn", new Source("sharedassets30.assets.resS", 7165520L, 2048, 1024, 12, 12, 2796240, 0xd2252f9b4fb24f19UL) },
            { "Ravine_02_D_autumn", new Source("sharedassets28.assets.resS", 140797744L, 2048, 2048, 12, 12, 5592432, 0x12f4a45e48952979UL) },
            { "Ravine_08_D_autumn", new Source("sharedassets5.assets.resS", 997780864L, 2048, 1024, 12, 12, 2796240, 0x42c07f7714efa15fUL) },
            { "grass_dry1_Atlas", new Source("sharedassets5.assets.resS", 580875584L, 256, 512, 12, 10, 174800, 0xe223527b3e160325UL) },
            { "brush_dry02_Atlas", new Source("sharedassets17.assets.resS", 19617104L, 1024, 1024, 12, 3, 1376256, 0x90be89e3db4bd525UL) },
            { "pine05_Atlas_Billboards", new Source("sharedassets17.assets.resS", 55203680L, 512, 512, 12, 2, 327680, 0x009d3b142100ec97UL) },
            { "swamp_autumn", new Source("sharedassets25.assets.resS", 352351184L, 1024, 1024, 12, 11, 1398128, 0xe0894fdb40fa50dcUL) },
            { "T_Swamp_A_autumn", new Source("sharedassets25.assets.resS", 234041600L, 1024, 1024, 12, 11, 1398128, 0x5fa0264cdac3b55cUL) },
        };

        // the game files' sizes: another size is another game version
        private static readonly Dictionary<string, long> Sizes = new Dictionary<string, long>
        {
            { "sharedassets138.assets.resS", 25682080L },
            { "sharedassets17.assets.resS", 151108192L },
            { "sharedassets19.assets.resS", 71220832L },
            { "sharedassets193.assets.resS", 30618432L },
            { "sharedassets221.assets.resS", 103072448L },
            { "sharedassets234.assets.resS", 79108768L },
            { "sharedassets25.assets.resS", 374065840L },
            { "sharedassets28.assets.resS", 977761072L },
            { "sharedassets30.assets.resS", 276862336L },
            { "sharedassets43.assets.resS", 768599248L },
            { "sharedassets5.assets.resS", 1287346240L },
            { "sharedassets8.assets.resS", 318061456L },
        };

        // distant tree (start of its name): orange in autumn, mean linear leaf colour in autumn, winter, summer, spring,
        // early spring and late autumn;
        // and how many of its leaves are left in those three (as on 4.1's own distant trees)
        private static readonly Leaf[] Leaves =
        {
            new Leaf("birch", true, new[] { 0.1889f, 0.0406f, 0.0000f }, new[] { 0.2741f, 0.2612f, 0.2468f }, new[] { 0.0527f, 0.0904f, 0.0141f },
                new[] { 0.0901f, 0.1560f, 0.0460f }, new[] { 0.0329f, 0.0224f, 0.0118f }, new[] { 0.0461f, 0.0098f, 0.0000f }, new[] { 0.3f, 0.25f, 0.6f }),
            new Leaf("tree", true, new[] { 0.3913f, 0.0903f, 0.0000f }, new[] { 0.3454f, 0.3140f, 0.2664f }, new[] { 0.0968f, 0.1626f, 0.0377f },
                new[] { 0.0961f, 0.1504f, 0.0630f }, new[] { 0.1418f, 0.1118f, 0.0753f }, new[] { 0.0774f, 0.0171f, 0.0000f }, new[] { 0.75f, 0.5f, 0.65f }),
            new Leaf("filbert_dry", true, new[] { 0.3913f, 0.0903f, 0.0000f }, new[] { 0.3454f, 0.3140f, 0.2664f }, new[] { 0.1598f, 0.3419f, 0.0793f },
                new[] { 0.0961f, 0.1504f, 0.0630f }, new[] { 0.1418f, 0.1118f, 0.0753f }, new[] { 0.0774f, 0.0171f, 0.0000f }, new[] { 0.75f, 0.65f, 0.65f }),
            new Leaf("filbert", true, new[] { 0.3913f, 0.0903f, 0.0000f }, new[] { 0.3454f, 0.3140f, 0.2664f }, new[] { 0.0968f, 0.1626f, 0.0377f },
                new[] { 0.0961f, 0.1504f, 0.0630f }, new[] { 0.1418f, 0.1118f, 0.0753f }, new[] { 0.0774f, 0.0171f, 0.0000f }, new[] { 0.75f, 0.65f, 0.65f }),
            new Leaf("fibert", true, new[] { 0.3913f, 0.0903f, 0.0000f }, new[] { 0.3454f, 0.3140f, 0.2664f }, new[] { 0.0968f, 0.1626f, 0.0377f },
                new[] { 0.0961f, 0.1504f, 0.0630f }, new[] { 0.1418f, 0.1118f, 0.0753f }, new[] { 0.0774f, 0.0171f, 0.0000f }, new[] { 0.75f, 0.65f, 0.65f }),
            new Leaf("ash_bush", true, new[] { 0.2648f, 0.0564f, 0.0000f }, new[] { 0.3073f, 0.2932f, 0.2802f }, new[] { 0.0937f, 0.1599f, 0.0428f },
                new[] { 0.0898f, 0.1340f, 0.0548f }, new[] { 0.0623f, 0.0507f, 0.0393f }, new[] { 0.0741f, 0.0169f, 0.0000f }, new[] { 0.8f, 0.1f, 0.75f }),
            new Leaf("ash", true, new[] { 0.2941f, 0.0635f, 0.0000f }, new[] { 0.3032f, 0.2887f, 0.2761f }, new[] { 0.0931f, 0.1582f, 0.0435f },
                new[] { 0.0764f, 0.1133f, 0.0472f }, new[] { 0.0595f, 0.0476f, 0.0366f }, new[] { 0.0668f, 0.0159f, 0.0000f }, new[] { 0.4f, 0.05f, 0.35f }),
            new Leaf("fern", true, new[] { 0.3918f, 0.1029f, 0.0000f }, new[] { 0.8293f, 0.8168f, 0.8040f }, new[] { 0.0490f, 0.0968f, 0.0150f },
                new[] { 0.0648f, 0.1725f, 0.0234f }, new[] { 0.1287f, 0.0937f, 0.0576f }, new[] { 0.1231f, 0.0244f, 0.0000f }, new[] { 0.95f, 1f, 0.75f }),
            new Leaf("plant_wolf", true, new[] { 0.1764f, 0.0422f, 0.0000f }, new[] { 0.3027f, 0.2601f, 0.2252f }, new[] { 0.1026f, 0.1398f, 0.0608f },
                new[] { 0.0518f, 0.1951f, 0.0389f }, new[] { 0.1018f, 0.0722f, 0.0477f }, new[] { 0.0628f, 0.0156f, 0.0000f }, new[] { 1f, 1f, 1f }),
            new Leaf("camomile", true, new[] { 0.1400f, 0.0472f, 0.0000f }, new[] { 0.2207f, 0.1915f, 0.1353f }, new[] { 0.1109f, 0.1894f, 0.0702f },
                new[] { 0.0898f, 0.1234f, 0.0443f }, new[] { 0.0960f, 0.1254f, 0.0418f }, new[] { 0.0695f, 0.0206f, 0.0000f }, new[] { 1f, 1f, 1f }),
            new Leaf("privet_hedge_2", true, new[] { 0.1627f, 0.0265f, 0.0000f }, new[] { 0.2214f, 0.2047f, 0.1958f }, new[] { 0.0595f, 0.0922f, 0.0134f },
                new[] { 0.1654f, 0.3187f, 0.0248f }, new[] { 0.0682f, 0.0559f, 0.0243f }, new[] { 0.0720f, 0.0147f, 0.0001f }, new[] { 1f, 1f, 1f }),
            new Leaf("privet_hedge", true, new[] { 0.1973f, 0.0317f, 0.0000f }, new[] { 0.2440f, 0.2281f, 0.2136f }, new[] { 0.0584f, 0.0908f, 0.0132f },
                new[] { 0.1633f, 0.3170f, 0.0247f }, new[] { 0.0767f, 0.0710f, 0.0249f }, new[] { 0.1291f, 0.0224f, 0.0000f }, new[] { 1f, 1f, 1f }),
            new Leaf("pine", false, new[] { 0.1460f, 0.1559f, 0.0460f }, new[] { 0.5111f, 0.5193f, 0.4659f }, new[] { 0.0848f, 0.1671f, 0.0249f },
                new[] { 0.1205f, 0.1646f, 0.0483f }, new[] { 0.1065f, 0.1137f, 0.0336f }, new[] { 0.1460f, 0.1559f, 0.0460f }, new[] { 1f, 1f, 1f }),
            new Leaf("oduvanchik", false, new[] { 0.1333f, 0.1299f, 0.0682f }, new[] { 0.2166f, 0.2098f, 0.1762f }, new[] { 0.0464f, 0.0693f, 0.0161f },
                new[] { 0.0818f, 0.0909f, 0.0387f }, new[] { 0.1250f, 0.1211f, 0.1017f }, new[] { 0.1333f, 0.1299f, 0.0682f }, new[] { 1f, 1f, 1f }),
            new Leaf("chamaenerion", false, new[] { 0.0886f, 0.0829f, 0.0375f }, new[] { 0.4891f, 0.4610f, 0.4276f }, new[] { 0.1181f, 0.1639f, 0.0612f },
                new[] { 0.0644f, 0.0918f, 0.0318f }, new[] { 0.2822f, 0.2660f, 0.2467f }, new[] { 0.1576f, 0.1062f, 0.0831f }, new[] { 1f, 1f, 1f }),
            new Leaf("grass02", false, new[] { 0.1239f, 0.0855f, 0.0436f }, new[] { 0.3618f, 0.3192f, 0.2712f }, new[] { 0.0640f, 0.1025f, 0.0163f },
                new[] { 0.1227f, 0.2883f, 0.0550f }, new[] { 0.0904f, 0.0624f, 0.0318f }, new[] { 0.0872f, 0.0562f, 0.0277f }, new[] { 1f, 1f, 1f }),
        };

        private static readonly float[] PineCards = new[] { 0.6036f, 0.3900f, 0.5407f };

        // where the grass is on the earth slopes: 32 rows of 64 cells, bottom row first; mean linear colour of the
        // grass in summer and in autumn
        private static readonly Slope[] Slopes =
        {
            new Slope("Ravine_01", new[] { 0.0591f, 0.0798f, 0.0189f }, new[] { 0.1180f, 0.0824f, 0.0477f }, new ulong[]
            {
                0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000005800000000UL,
                0x000001fc68000000UL, 0x000003fffe000000UL, 0x07c07ffffff22000UL, 0x1ffffffffffff800UL,
                0x3fffffffffffff80UL, 0x3fffffffffffffc0UL, 0x3ffffffffffffff8UL, 0x3ffffffffffffff8UL,
                0x3ffffffffffffffcUL, 0x3ffffffffffffff8UL, 0x000007ffffe00000UL, 0x0000000000000000UL,
                0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
                0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
                0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
                0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
            }),
            new Slope("Ravine_02", new[] { 0.0686f, 0.0903f, 0.0236f }, new[] { 0.1312f, 0.0923f, 0.0580f }, new ulong[]
            {
                0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
                0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
                0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
                0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
                0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
                0x0000000000000000UL, 0x0000000000000000UL, 0x0e61ff8360000000UL, 0xfffffffffffcc040UL,
                0xfffffffffffffff8UL, 0xfffffffffffffffcUL, 0xffffffffffffffffUL, 0xffffffffffffffffUL,
                0xffffffffffffffffUL, 0xffffffffffffffffUL, 0xffffffffffffffffUL, 0xffffffffffffffffUL,
            }),
            new Slope("Ravine_08", new[] { 0.0354f, 0.0470f, 0.0117f }, new[] { 0.1132f, 0.0789f, 0.0459f }, new ulong[]
            {
                0x0000000080000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
                0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
                0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
                0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL, 0x0000000000000000UL,
                0x0000000000000000UL, 0xc000000000000000UL, 0xe000000000000000UL, 0xfc00000000003fe0UL,
                0xffe000000000ffffUL, 0xfff900000001ffffUL, 0xffffe000000fffffUL, 0xffffe00007ffffffUL,
                0xffffe0000fffffffUL, 0xfffff001ffffffffUL, 0xffffffffffffffffUL, 0xffffffffffffffffUL,
                0xffffffffffffffffUL, 0xffffffffffffffffUL, 0xffffffffffffffffUL, 0xffffffffffffffffUL,
            }),
        };

        // swamp ground: mean linear colour in autumn, summer and winter
        private static readonly Swamp[] Swamps =
        {
            new Swamp("swamp", new[] { 0.1833f, 0.1737f, 0.1177f }, new[] { 0.1833f, 0.1737f, 0.1177f }, new[] { 0.5683f, 0.5660f, 0.5624f }),
            new Swamp("T_Swamp_A", new[] { 0.0651f, 0.0674f, 0.0267f }, new[] { 0.0651f, 0.0674f, 0.0267f }, new[] { 0.3176f, 0.3161f, 0.2993f }),
        };

        // BC7's fixed tables
        private static readonly ushort[] P2 = { 0xcccc, 0x8888, 0xeeee, 0xecc8, 0xc880, 0xfeec, 0xfec8, 0xec80, 0xc800, 0xffec, 0xfe80, 0xe800, 0xffe8, 0xff00, 0xfff0, 0xf000, 0xf710, 0x008e, 0x7100, 0x08ce, 0x008c, 0x7310, 0x3100, 0x8cce, 0x088c, 0x3110, 0x6666, 0x366c, 0x17e8, 0x0ff0, 0x718e, 0x399c, 0xaaaa, 0xf0f0, 0x5a5a, 0x33cc, 0x3c3c, 0x55aa, 0x9696, 0xa55a, 0x73ce, 0x13c8, 0x324c, 0x3bdc, 0x6996, 0xc33c, 0x9966, 0x0660, 0x0272, 0x04e4, 0x4e40, 0x2720, 0xc936, 0x936c, 0x39c6, 0x639c, 0x9336, 0x9cc6, 0x817e, 0xe718, 0xccf0, 0x0fcc, 0x7744, 0xee22 };
        private static readonly uint[] P3 = { 0xaa685050u, 0x6a5a5040u, 0x5a5a4200u, 0x5450a0a8u, 0xa5a50000u, 0xa0a05050u, 0x5555a0a0u, 0x5a5a5050u, 0xaa550000u, 0xaa555500u, 0xaaaa5500u, 0x90909090u, 0x94949494u, 0xa4a4a4a4u, 0xa9a59450u, 0x2a0a4250u, 0xa5945040u, 0x0a425054u, 0xa5a5a500u, 0x55a0a0a0u, 0xa8a85454u, 0x6a6a4040u, 0xa4a45000u, 0x1a1a0500u, 0x0050a4a4u, 0xaaa59090u, 0x14696914u, 0x69691400u, 0xa08585a0u, 0xaa821414u, 0x50a4a450u, 0x6a5a0200u, 0xa9a58000u, 0x5090a0a8u, 0xa8a09050u, 0x24242424u, 0x00aa5500u, 0x24924924u, 0x24499224u, 0x50a50a50u, 0x500aa550u, 0xaaaa4444u, 0x66660000u, 0xa5a0a5a0u, 0x50a050a0u, 0x69286928u, 0x44aaaa44u, 0x66666600u, 0xaa444444u, 0x54a854a8u, 0x95809580u, 0x96969600u, 0xa85454a8u, 0x80959580u, 0xaa141414u, 0x96960000u, 0xaaaa1414u, 0xa05050a0u, 0xa0a5a5a0u, 0x96000000u, 0x40804080u, 0xa9a8a9a8u, 0xaaaaaa44u, 0x2a4a5254u };
        private static readonly byte[] A2 = { 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 2, 8, 2, 2, 8, 8, 15, 2, 8, 2, 2, 8, 8, 2, 2, 15, 15, 6, 8, 2, 8, 15, 15, 2, 8, 2, 2, 2, 15, 15, 6, 6, 2, 6, 8, 15, 15, 2, 2, 15, 15, 15, 15, 15, 2, 2, 15 };
        private static readonly byte[] A3a = { 3, 3, 15, 15, 8, 3, 15, 15, 8, 8, 6, 6, 6, 5, 3, 3, 3, 3, 8, 15, 3, 3, 6, 10, 5, 8, 8, 6, 8, 5, 15, 15, 8, 15, 3, 5, 6, 10, 8, 15, 15, 3, 15, 5, 15, 15, 15, 15, 3, 15, 5, 5, 5, 8, 5, 10, 5, 10, 8, 13, 15, 12, 3, 3 };
        private static readonly byte[] A3b = { 15, 8, 8, 3, 15, 15, 3, 8, 15, 15, 15, 15, 15, 15, 15, 8, 15, 8, 15, 3, 15, 8, 15, 8, 3, 15, 6, 10, 15, 15, 10, 8, 15, 3, 15, 10, 10, 8, 9, 10, 6, 15, 8, 15, 3, 6, 6, 8, 15, 3, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 3, 15, 15, 8 };
    }
}
