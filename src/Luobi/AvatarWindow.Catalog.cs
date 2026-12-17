using System;
using System.Windows.Controls;

namespace Luobi;

internal sealed partial class AvatarWindow
{
    private sealed record PetGroup(string Zh, string En, (string Zh, string En)[] Names);

    // Same clip order and bilingual names as native/ui/pet_labels.h.
    private static readonly PetGroup[] PetSkins =
    [
        new("萌宠", "Animals",
        [
            ("黑猫铃铛", "Bell Cat"), ("垂耳兔", "Floppy Bunny"),
            ("竹林熊猫", "Panda"), ("橘子小狐", "Fox"),
            ("青蛙雨衣", "Frog Raincoat"), ("蜜蜂条纹", "Honeybee"),
            ("小鹿披肩", "Fawn"), ("海蓝鲨鱼", "Blue Shark"),
            ("樱花小猪", "Piglet"), ("青柠恐龙", "Dinosaur"),
        ]),
        new("自然", "Nature",
        [
            ("草莓糖", "Strawberry"), ("蘑菇斗篷", "Toadstool"),
            ("柚子汽水", "Yuzu"), ("向阳花", "Sunflower"),
            ("西瓜冰沙", "Watermelon"), ("花瓣裙", "Peony"),
            ("团团葡萄", "Grapes"), ("椰林菠萝", "Pineapple"),
            ("珊瑚贝壳", "Seashell"), ("雨后彩虹", "Rainbow"),
        ]),
        new("职业", "Careers",
        [
            ("奶油主厨", "Pastry Chef"), ("远航船长", "Captain"),
            ("橙子工匠", "Builder"), ("邮差蓝", "Mail Carrier"),
            ("森林侦探", "Detective"), ("画室贝雷", "Painter"),
            ("胶片导演", "Film Director"), ("毕业典礼", "Graduate"),
            ("田园草帽", "Gardener"), ("咖啡师", "Barista"),
        ]),
        new("奇幻", "Fantasy",
        [
            ("宝石王冠", "Jewel Crown"), ("月夜巫师", "Moon Mage"),
            ("翡翠小龙", "Jade Dragon"), ("星云天使", "Angel"),
            ("马戏团", "Harlequin"), ("魔术礼帽", "Illusionist"),
            ("海底人鱼", "Mermaid"), ("发条精灵", "Clockwork"),
            ("雪国精灵", "Snow Fairy"), ("南瓜夜", "Pumpkin"),
        ]),
        new("运动", "Sports",
        [
            ("棒球新秀", "Rookie"), ("泳池派对", "Swimmer"),
            ("单板滑雪", "Snowboarder"), ("公路骑手", "Cyclist"),
            ("网球甜心", "Tennis"), ("街舞少年", "Street Dance"),
            ("旋风跑者", "Sprinter"), ("冲浪日光", "Surfer"),
            ("篮球队长", "Hoops"), ("巅峰探险", "Climber"),
        ]),
    ];

    private static readonly PetGroup[] PetActions =
    [
        new("日常", "Everyday",
        [
            ("散步", "Walk"), ("跳跃", "Hop"),
            ("滑行", "Skate"), ("飞行", "Fly"),
            ("骑行", "Ride"), ("挥手", "Wave"),
            ("跳舞", "Dance"), ("转圈", "Spin"),
            ("睡觉", "Sleep"), ("伸懒腰", "Stretch"),
            ("比心", "Heart"), ("喝饮料", "Sip"),
            ("看书", "Read"),
        ]),
        new("特技", "Stunts",
        [
            ("流星俯冲", "Meteor dive"), ("弹簧蹦床", "Trampoline"),
            ("空中翻筋斗", "Somersault"), ("侧手翻", "Cartwheel"),
            ("螺旋升空", "Spiral climb"), ("钟摆大回环", "Pendulum"),
            ("折返冲刺", "Shuttle run"), ("八字穿梭", "Figure eight"),
            ("弹力球", "Bouncy ball"), ("火箭发射", "Blastoff"),
        ]),
        new("天空", "Sky",
        [
            ("彩虹滑翔", "Rainbow glide"), ("撑伞飘落", "Parachute"),
            ("气球旅行", "Balloon ride"), ("纸飞机", "Paper plane"),
            ("乘风筝", "Kite ride"), ("乘云冲浪", "Cloud surf"),
            ("萤火追逐", "Fireflies"), ("龙卷风", "Twister"),
            ("雪花飘舞", "Snowfall"), ("月球漫步", "Moonwalk"),
        ]),
        new("运动", "Sports",
        [
            ("跳绳", "Jump rope"), ("跨栏飞跃", "Hurdles"),
            ("篮球灌篮", "Slam dunk"), ("足球倒钩", "Bicycle kick"),
            ("花样滑冰", "Ice skating"), ("滑雪回转", "Slalom"),
            ("游泳", "Swimming"), ("跳水", "High dive"),
            ("独轮车", "Unicycle"), ("撑杆跳", "Pole vault"),
        ]),
        new("舞蹈", "Dance",
        [
            ("霹雳舞", "Breakdance"), ("芭蕾旋转", "Ballet spin"),
            ("踢踏舞", "Tap dance"), ("开合跳", "Star jumps"),
            ("丝带舞", "Ribbon dance"), ("街舞滑步", "Slide step"),
            ("鼓点蹦跳", "Drum bounce"), ("扇子舞", "Fan dance"),
            ("舞狮", "Lion dance"), ("迪斯科", "Disco"),
        ]),
        new("奇幻", "Magic",
        [
            ("魔法瞬移", "Teleport"), ("星环公转", "Star orbit"),
            ("泡泡浮潜", "Bubble dive"), ("烟花绽放", "Fireworks"),
            ("磁力吸附", "Magnet"), ("彩笔画弧", "Paint an arc"),
            ("小鱼跃浪", "Flying fish"), ("蝴蝶翩飞", "Butterfly"),
            ("飞毯旅行", "Magic carpet"), ("爱心轨迹", "Heart loop"),
        ]),
    ];

    private void AddPetCatalog(ContextMenu menu)
    {
        void Catalog(string title, PetGroup[] groups, bool outfits)
        {
            var catalog = new MenuItem { Header = title };
            menu.Items.Add(catalog);
            int offset = outfits ? 0 : 1;
            int selected = outfits ? requestedSkin : pet == null ? -1 : LastPetAction;
            foreach (var group in groups)
            {
                int start = offset;
                offset += group.Names.Length;
                var page = new MenuItem
                {
                    Header = L(group.Zh, group.En), IsChecked = selected >= start && selected < offset
                };
                catalog.Items.Add(page);
                void AddChoice(int i)
                {
                    int id = start + i;
                    var (zh, en) = group.Names[i];
                    var item = new MenuItem { Header = L(zh, en), IsChecked = id == selected };
                    item.Click += (_, _) =>
                    {
                        menu.IsOpen = false;
                        _ = outfits ? ChoosePet(id, 0) : ChoosePet(Math.Max(0, requestedSkin), id);
                    };
                    page.Items.Add(item);
                }
                // Keep a real first child for keyboard focus, then fill only the
                // opened page instead of building 113 controls on every right click.
                AddChoice(0);
                page.SubmenuOpened += (_, e) =>
                {
                    if (e.OriginalSource != page) return;
                    for (int i = page.Items.Count; i < group.Names.Length; ++i) AddChoice(i);
                };
            }
        }

        Catalog(L("像素皮肤", "Pixel outfits"), PetSkins, outfits: true);
        Catalog(L("像素动作", "Pixel actions"), PetActions, outfits: false);
        var shuffle = new MenuItem
        {
            Header = L("随机换装和动作", "Shuffle outfit and action"), InputGestureText = TrickHint ?? ""
        };
        shuffle.Click += (_, _) => { menu.IsOpen = false; ShufflePet(); };
        menu.Items.Add(shuffle);
    }
}
