using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace Luobi;

internal sealed partial class AvatarWindow
{
    private readonly string packFile;
    private LeftyPack? pack;
    private CancellationTokenSource? updating;
    private LeftyClip? SelectedAccessory => pack?.Outfits.FirstOrDefault(item => item.Id == options.ExtraOutfit);

    internal async Task RefreshPack(Func<string, CancellationToken, Task<LeftyPack?>> update)
    {
        if (updating != null || !IsVisible) return;
        using var request = updating = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        void Report(string zh,string en)
        {
            if (!IsVisible) return;
            PauseChat();
            Say(L(zh,en), Environment.TickCount64, updateStatus:true);
        }
        figure.InterruptIdle();
        Report("正在找新花样…","Checking for new looks…");
        try
        {
            var latest = await update(packFile,request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (latest == null) Report("暂时没有新花样。","No new looks yet.");
            else
            {
                pack = latest;
                figure.Wear(SelectedAccessory);
                Report("更新好啦！右键看看新花样。","Updated! Right-click to explore.");
            }
        }
        catch (Exception)
        {
            Report("没能更新，原有装扮仍可用。","Update failed. Your current looks are still available.");
        }
        finally { updating = null; }
    }

    private void AddDownloaded(ContextMenu menu,MenuItem group,bool outfits)
    {
        if (pack == null) return;
        var clips = outfits ? pack.Outfits : pack.Actions;
        if (clips.Length == 0) return;
        group.Items.Add(new Separator());
        foreach (var clip in clips)
        {
            var item = new MenuItem
            {
                Header = L(clip.Zh,clip.En), Tag = clip.Id,
                IsChecked = outfits && !options.Portrait && clip.Id == options.ExtraOutfit
            };
            item.Click += (_,_) =>
            {
                menu.IsOpen = false;
                PauseChat();
                if (outfits) Change(options with { Portrait = false, Costume = TypingAvatar.Outfit.None, ExtraOutfit = clip.Id });
                else figure.TryIdle(TypingAvatar.IdleMove.Extra, requested:true, clip:clip);
            };
            group.Items.Add(item);
        }
    }
}
