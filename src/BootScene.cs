// AlarmNow 부팅 애니메이션 장면 (NowKit/Boot/gen_boot.py 가 만든 파일. 고치려면 거기서)
internal static class BootScene
{
    public static readonly int Light = 0xFFC23D, Dark = 0xE58A00, Ms = 980;
    public static readonly string[] Parts =
    {
        "S|M37,57a17,17 0 1,0 34,0a17,17 0 1,0 -34,0z|p 54 57;sh 560 960 11",
        "S|M54,57v-11|p 54 57;r 90 560 -720 0;sh 560 960 11",
        "S|M54,57l7,4|p 54 57;r 90 560 -360 0;sh 560 960 11",
        "S|M33,41a9,9 0 0,1 10,-9|p 54 57;sh 560 960 11",
        "S|M75,41a9,9 0 0,0 -10,-9|p 54 57;sh 560 960 11",
        "S|M43,72l-4,5M65,72l4,5|p 54 57;sh 560 960 11",
        "F|M50.2,57a3.8,3.8 0 1,0 7.6,0a3.8,3.8 0 1,0 -7.6,0z|p 54 57;sh 560 960 11",
        "W|560",
        "W|690",
    };
}
