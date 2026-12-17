#pragma once
#include <windows.h>
#include <commctrl.h>
#include <array>
#include <algorithm>
#include <string>

namespace lefty {
constexpr WORD ctrl = HOTKEYF_CONTROL << 8, shifted = (HOTKEYF_CONTROL | HOTKEYF_SHIFT) << 8;
enum Command { Desk=1, Quick, Recent, Save, Find, Pin, Lang, Theme, Hotkeys, Reset, Tutorial, Exit, Search,
               Apps, Snap, Record, Scroll, Favorites, Clear, Note, StartTyping, Voice, VoiceSettings,
               Translate, Updates, CancelJob, Character, Thanks, Confirm, ImageTools, CopyCapture, PinCapture,
               CopyFull, More, PauseDownload, Trick, RestorePins, RestoreAll };
enum class Scope { Global, Editor, Workspace, History, Target, Image };
struct Binding {
    Command id;
    Scope scope;
    WORD key;
    const wchar_t* zh;
    const wchar_t* en;
    const wchar_t* detail;
    const wchar_t* englishDetail;
    const wchar_t* aliases;
};
// Indices are the saved v2 shortcut slots. Names come from the full 02:27
// build; descriptions and old names are searchable, never part of the label.
inline constexpr std::array<Binding,31> commands{{
    {Quick,Scope::Global,ctrl|'1',L"说写就写",L"Jot It Down",L"快写",L"Quick note",L"随手一记 Quick entry"},
    {Recent,Scope::Global,ctrl|'2',L"最近",L"Memory Lane",L"最近记录",L"Recent notes",L"刚写了啥 最近快写 历史"},
    {Desk,Scope::Global,ctrl|'3',L"闪现",L"Peekaboo",L"显示或收起工作台",L"Toggle workspace",L"开工收工 Clock In / Out"},
    {Snap,Scope::Global,ctrl|'4',L"截个der",L"Snap It",L"截图",L"Capture",L"咔嚓 薅文字 取词 OCR Grab Text"},
    {Record,Scope::Global,shifted|'3',L"开录",L"Roll Camera",L"区域录屏和动图",L"Record video or animation",L"录制 动画"},
    {Scroll,Scope::Global,shifted|'4',L"一截到底",L"The Long Shot",L"滚动长截图",L"Scrolling capture",L"长图 scroll"},
    {Save,Scope::Editor,ctrl|'S',L"保存",L"Save",L"保存并复制",L"Save and copy",L"存好顺便抄 Save & Copy"},
    {Voice,Scope::Editor,ctrl|'W',L"听我说",L"Talk to Type",L"开始或结束听写",L"Start or stop dictation",L"语音转文字 语音输入 动嘴不动手 Speech to text"},
    {VoiceSettings,Scope::Editor,shifted|'W',L"语音设置",L"Voice Settings",L"语音输入设置",L"Voice settings",L"调调嗓子 麦克风 Mic Check"},
    {Translate,Scope::Editor,ctrl|'Q',L"啥意思",L"What’s That Mean?",L"中英互译",L"Translation",L"说人话 翻译"},
    {StartTyping,Scope::Editor,shifted|'D',L"不让粘贴？",L"Type for Me",L"模拟手动输入",L"Simulate typing",L"替我敲 模拟输入"},
    {Confirm,Scope::Target,ctrl|'F',L"真敲了啊",L"Go for It",L"确认模拟输入",L"Confirm typing",L"确认键"},
    {Theme,Scope::Editor,ctrl|'R',L"皮肤",L"Make It Mine",L"语言与主题",L"Language and theme",L"语音与主题 换身行头 外观 Appearance"},
    {Pin,Scope::Editor,ctrl|'T',L"钉住",L"Pin It",L"置顶",L"Always on top",L"钉住它"},
    {Search,Scope::Editor,shifted|'F',L"搜它",L"Look It Up",L"搜索",L"Search the web",L"必应 Bing"},
    {ImageTools,Scope::Editor,shifted|'B',L"拍点啥",L"Screen Grabs",L"截图与录屏",L"Capture and record",L"截图工具"},
    {PinCapture,Scope::Image,shifted|'T',L"贴这儿",L"Stick It Here",L"置顶截图",L"Pin capture",L"贴图"},
    {CopyCapture,Scope::Image,shifted|'C',L"抄张图",L"Copy Pic",L"复制截图",L"Copy capture",L"复制图片"},
    {CopyFull,Scope::Image,shifted|'S',L"全抄走",L"Grab All Text",L"复制识别全文",L"Copy recognized text",L"OCR"},
    {More,Scope::Editor,shifted|'E',L"还有呢",L"More Goodies",L"更多",L"More",L"菜单"},
    {Tutorial,Scope::Editor,shifted|'1',L"动画教程",L"Animated Tour",L"新手教程",L"Getting started",L"带我飞 Show Me Around"},
    {Updates,Scope::Editor,shifted|'5',L"有新活吗",L"What’s New?",L"检查更新",L"Check for updates",L"版本"},
    {Reset,Scope::Editor,shifted|'R',L"打回原形",L"Back to Basics",L"恢复默认外观",L"Restore default appearance",L"重置"},
    {Note,Scope::History,ctrl|'D',L"复制所选",L"Copy Selected",L"复制所选记录",L"Copy selected note",L"抄这条 Copy This One"},
    {Clear,Scope::History,shifted|'2',L"清空最近",L"Clear Recent",L"清空最近记录",L"Clear recent notes",L"忘个精光 Wipe the Slate"},
    {Favorites,Scope::Editor,ctrl|'B',L"好喜欢",L"My Faves",L"功能",L"Features",L"常用功能 收藏 星标 Favorites"},
    {Hotkeys,Scope::Editor,shifted|'Q',L"一键搞定",L"Hotkeys",L"快捷键",L"Keyboard shortcuts",L"按键"},
    {Apps,Scope::Editor,shifted|'G',L"滚",L"Good Riddance",L"卸载软件",L"Uninstall apps",L"移除 残留"},
    {Find,Scope::Editor,ctrl|'G',L"找个东西",L"Where’s My File?",L"查找文件",L"Find files",L"上哪儿找去 文件去哪了 File search"},
    {Character,Scope::Workspace,shifted|'A',L"小左",L"Lefty",L"左撇子像素小人",L"Left-handed pixel pal",L"摸鱼搭子 打字角色 Desk Buddy 头像"},
    {Trick,Scope::Global,ctrl|VK_SPACE,L"来个活",L"Random trick",L"小左随机换装和动作",L"Shuffle outfit and action",L"整活"}
}};
using Keys=std::array<WORD,commands.size()>;
using Order=std::array<BYTE,commands.size()>;
inline constexpr size_t slot(Command id) {
    for (size_t i=0;i<commands.size();++i) if (commands[i].id==id) return i;
    return commands.size();
}
inline constexpr DWORD bit(Command id) {
    return slot(id)<commands.size()?1ul<<slot(id):0;
}
inline constexpr Keys defaults=[] {
    Keys k{};
    for (size_t i=0;i<commands.size();++i) k[i]=commands[i].key;
    return k;
}();
inline constexpr Order originalOrder=[] {
    Order order{};
    size_t i=0;
    for (auto c:{Quick,Recent,Desk,Snap,Confirm,Save,Voice,Theme,Pin,Search,StartTyping,VoiceSettings,
            ImageTools,Scroll,Record,PinCapture,CopyCapture,CopyFull,More,Tutorial,Updates,Reset,Note,Clear,
            Favorites,Hotkeys,Translate,Apps,Find,Character,Trick}) order[i++]=static_cast<BYTE>(slot(c));
    return order;
}();
inline constexpr DWORD initialPins=bit(Voice)|bit(Snap)|bit(Translate);
inline constexpr DWORD essential=bit(Desk)|bit(Save)|bit(Favorites)|bit(Hotkeys)|bit(More);
inline constexpr DWORD captures=bit(PinCapture)|bit(CopyCapture)|bit(CopyFull);
inline constexpr DWORD modes=bit(Snap)|bit(Scroll)|bit(Record);
inline constexpr DWORD typingCommands=bit(StartTyping)|bit(Confirm);
inline constexpr DWORD historyCommands=bit(Recent)|bit(Note)|bit(Clear);
inline const wchar_t* title(Command id,bool english) {
    if (id==Exit) return english?L"Quit and clear drafts":L"退出并清除记录";
    if (id==Thanks) return english?L"Tip":L"赏你了";
    if (id==RestorePins) return english?L"Restore pins":L"恢复贴图";
    if (id==RestoreAll) return english?L"Restore all features":L"恢复全部功能";
    if (slot(id)>=commands.size()) return L"";
    auto& item=commands[slot(id)];
    return english?item.en:item.zh;
}
inline WORD chord(WPARAM vk) {
    int mods=0;
    if (GetKeyState(VK_CONTROL)<0) mods|=HOTKEYF_CONTROL;
    if (GetKeyState(VK_SHIFT)<0) mods|=HOTKEYF_SHIFT;
    if (GetKeyState(VK_MENU)<0) mods|=HOTKEYF_ALT;
    return MAKEWORD(vk,mods);
}
inline UINT registration(WORD key) {
    UINT flags=MOD_NOREPEAT;
    if (HIBYTE(key)&HOTKEYF_CONTROL) flags|=MOD_CONTROL;
    if (HIBYTE(key)&HOTKEYF_ALT) flags|=MOD_ALT;
    if (HIBYTE(key)&HOTKEYF_SHIFT) flags|=MOD_SHIFT;
    return flags;
}
struct Settings {
    DWORD version{3}, english{}, theme{}, pinned{}, removed{}, favorites{initialPins};
    Keys keys{defaults};
    Order shortcutOrder{originalOrder},favoriteOrder{originalOrder};
    static constexpr auto path=L"Software\\Luobi\\LeftyNativePreview";
    static bool overlaps(Scope a,Scope b) {
        if (a==b || a==Scope::Global || b==Scope::Global || a==Scope::Target || b==Scope::Target) return true;
        return (a==Scope::Editor && b==Scope::Workspace) || (b==Scope::Editor && a==Scope::Workspace);
    }
    static bool valid(const Keys& values,DWORD active=~0ul) {
        for (size_t i=0;i<values.size();++i) {
            WORD k=values[i];
            if (!k) continue;
            wchar_t v=LOBYTE(k);
            int mods=HIBYTE(k);
            if (!(mods & (HOTKEYF_CONTROL|HOTKEYF_ALT)) || (mods & ~7) ||
                (v==VK_F4 && mods==HOTKEYF_ALT) ||
                !(v==VK_SPACE || (v>='0' && v<='9') || (v>='A' && v<='Z') ||
                  (v>=VK_F1 && v<=VK_F24 && v!=VK_F12) || (v>=VK_NUMPAD0 && v<=VK_NUMPAD9))) return false;
            if (mods==HOTKEYF_CONTROL && wcschr(L"ACVXYZ",v)) return false;
            if ((active&(1ul<<i))!=0)
                for (size_t j=0;j<i;++j) if ((active&(1ul<<j)) && values[j]==k && overlaps(commands[i].scope,commands[j].scope)) return false;
        }
        return true;
    }
    bool starred(Command id) const {return (favorites&bit(id))!=0;}
    void star(Command id,bool selected) {
        auto group=(bit(id)&typingCommands)?typingCommands:bit(id);
        if (selected) {
            favorites|=group;
            if (id==Clear || id==Note) favorites|=bit(Recent);
            if ((bit(id)&captures) && !(favorites&(bit(Snap)|bit(Scroll)))) favorites|=bit(Snap);
            if (id==Trick) favorites|=bit(Character);
            if (id==ImageTools && !(favorites&modes)) favorites|=bit(Snap);
        } else {
            favorites&=~group;
            if (id==Recent) favorites&=~historyCommands;
            if (id==Character) favorites&=~bit(Trick);
            if (!(favorites&(bit(Snap)|bit(Scroll)))) favorites&=~captures;
            if (!(favorites&modes)) favorites&=~bit(ImageTools);
        }
    }
    bool enabled(Command id) const {
        return !removed || !bit(id) || (essential&bit(id)) || starred(id);
    }
    Command captureEntry() const {
        for (auto id:{Snap,Scroll,Record}) if (enabled(id)) return id;
        return ImageTools;
    }
    bool validState() const {
        auto permutation=[](const Order& order) {
            DWORD found=0;
            for (auto index:order) {
                if (index>=commands.size() || (found&(1ul<<index))) return false;
                found|=1ul<<index;
            }
            return true;
        };
        return version==3 && english<2 && theme<3 && pinned<2 && removed<2 &&
            permutation(shortcutOrder) && permutation(favoriteOrder) && valid(keys,removed?(favorites|essential):~0ul);
    }
    WORD key(Command id) const {
        return enabled(id) && slot(id)<keys.size()?keys[slot(id)]:0;
    }
    int find(WORD k,Scope scope) const {
        for (size_t i=0;i<keys.size();++i)
            if (k && keys[i]==k && commands[i].scope==scope && enabled(commands[i].id)) return commands[i].id;
        return 0;
    }
    struct Previous {DWORD version,english,theme,pinned,reserved,visible;Keys keys;};
    bool migrate(const Previous& v) {
        if (v.version!=2 || v.english>1 || v.theme>2 || v.pinned>1 || !valid(v.keys)) return false;
        english=v.english;theme=v.theme;pinned=v.pinned;keys=v.keys;
        return true;
    }
    void load() {
        Settings candidate;
        DWORD n=sizeof(candidate);
        if (RegGetValueW(HKEY_CURRENT_USER,path,L"OptionsV3",RRF_RT_REG_BINARY,nullptr,&candidate,&n)==ERROR_SUCCESS &&
            n==sizeof(candidate) && candidate.validState()) {*this=candidate;return;}
        Previous v{};
        n=sizeof(v);
        if (RegGetValueW(HKEY_CURRENT_USER,path,L"OptionsV2",RRF_RT_REG_BINARY,nullptr,&v,&n)==ERROR_SUCCESS &&
            n==sizeof(v) && migrate(v)) return;
        struct Legacy {DWORD version,english,theme,pinned,reserved,visible;std::array<WORD,6> keys;} old{};
        n=sizeof(old);
        if (RegGetValueW(HKEY_CURRENT_USER,path,L"Options",RRF_RT_REG_BINARY,nullptr,&old,&n)==ERROR_SUCCESS &&
            n==sizeof(old) && old.version==1 && old.english<2 && old.theme<3 && old.pinned<2) {
            english=old.english;theme=old.theme;pinned=old.pinned;
            std::copy(old.keys.begin(),old.keys.end(),keys.begin());
            if (!valid(keys)) keys=defaults;
        }
    }
    bool save() const {
        return validState() && RegSetKeyValueW(HKEY_CURRENT_USER,path,L"OptionsV3",REG_BINARY,this,sizeof(*this))==ERROR_SUCCESS;
    }
    bool edit(HWND owner,bool pins);
};
inline std::wstring keyName(WORD key) {
    if (!key) return {};
    std::wstring s;
    if (HIBYTE(key)&HOTKEYF_CONTROL) s+=L"Ctrl+";
    if (HIBYTE(key)&HOTKEYF_ALT) s+=L"Alt+";
    if (HIBYTE(key)&HOTKEYF_SHIFT) s+=L"Shift+";
    if (LOBYTE(key)==VK_SPACE) return s+L"Space";
    wchar_t name[64]{};
    GetKeyNameTextW(static_cast<LONG>(MapVirtualKeyW(LOBYTE(key),MAPVK_VK_TO_VSC)<<16),name,64);
    return s+name;
}
void fileSearch(HWND owner,bool english);
void fileSearch(HWND owner,bool english,DWORD theme);
bool captureShortcutForSettings(WORD key);
bool checkSettings(HWND owner);
bool testSearch();
}
