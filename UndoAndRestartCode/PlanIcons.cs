using Godot;

namespace UndoAndRestartCode;

// Shapes share a 24-unit grid. Rasterize once per display size on the Godot thread.
internal static class PlanIcons
{
    internal enum Mark { Undo, Redo, History, Fork, Restart, Stairs, Map, Door, Choice, Coin, Sword, Card, Flask, Hourglass, Down, Right, Check, Boss, Elite, Rest, Treasure, Shop }
    private static readonly Dictionary<(Mark,int),Texture2D> Cache = new();

    private static string Art(Mark mark) => mark switch
    {
        Mark.Undo or Mark.Redo => """<path fill="#f2cd83" stroke="none" d="M10 2 1 10l9 8v-5c6-1 10 2 12 8 1-10-4-14-12-14Z"/><path stroke="#fff0bc" stroke-width="1.3" d="m4 10 5-5"/>""",
        Mark.History => """<path stroke="#85c7c6" d="M3 6h18M3 12h18M3 18h18"/><path fill="#f4ce80" stroke="none" d="m7 2 4 4-4 4-4-4Zm9 6 4 4-4 4-4-4Zm-8 6 4 4-4 4-4-4Z"/>""",
        Mark.Fork => """<path stroke="#8fd9d0" d="M6 17V7m0 10c0-6 12-3 12-10"/><circle cx="6" cy="5" r="2.6"/><circle cx="18" cy="5" r="2.6"/><circle fill="#ffda84" cx="6" cy="19" r="2.6"/>""",
        Mark.Restart => """<path d="M4 9a8.5 8.5 0 1 1 0 7M3 3v7h7"/><path fill="#91c9c1" stroke="none" d="m13 8 3.5 5-3.5 4-3.5-4Z"/>""",
        Mark.Stairs => """<path fill="#709c9e" d="M2 20v-5h6v-5h6V5h7v15Z"/><path stroke="#ffebaa" d="M5 3v5M2.5 5.5h5"/>""",
        Mark.Map => """<path fill="#325761" stroke="#91cfc7" d="m2 5 6-2 8 3 6-2v15l-6 2-8-3-6 2Zm6-2v15m8-12v15"/><path d="m5 14 6-5 3 4 5-3"/>""",
        Mark.Door => """<path d="M2 21h20M5 20V10a7 7 0 0 1 14 0v10"/><path stroke="#8ecbc9" d="M9 20V10a3 3 0 0 1 6 0v10"/>""",
        Mark.Choice => """<path stroke="#bda7e9" d="M7 8c0-7 11-7 10-1 0 4-5 4-5 8"/><path fill="#ffdd88" d="m12 18 2 2-2 2-2-2Z"/>""",
        Mark.Coin => """<circle fill="#976231" cx="12" cy="12" r="9"/><path fill="#ffe899" d="m12 6 4 6-4 6-4-6Z"/>""",
        Mark.Sword => """<path fill="#95b9cc" stroke="#d2e2eb" d="M7 13 17 3l5-1-1 5-10 10Z"/><path d="m5 11 8 8m-4-4-6 6m-1-2 3 3"/>""",
        Mark.Card => """<path stroke="#84b8e7" fill="#254660" d="m3 5 13-3 5 17-13 3Z"/><path fill="#efd69e" d="m11 8 4 3-2 5-4-3Z"/>""",
        Mark.Flask => """<path fill="#305e58" d="M8 3h8m-7 0v6a7 7 0 1 0 6 0V3"/><path fill="#77dec5" stroke="none" d="M7 14q3-2 6 0t4 0a5 5 0 1 1-10 0"/>""",
        Mark.Boss => """<path fill="#d96353" stroke="#ffb083" stroke-width="1.5" d="M2 5l6 6 4-9 4 9 6-6-3 13H5Z"/><path d="M6 21h12"/><path fill="#ffe8a1" stroke="none" d="m12 10 2.5 3-2.5 3-2.5-3Z"/>""",
        Mark.Elite => """<path fill="#8860ae" stroke="#d9b4ff" stroke-width="1.6" d="M2 3l6 5 4-2 4 2 6-5-2 11-4 6H8l-4-6Z"/><path stroke="#fff1b6" d="m6 12 3 2m9-2-3 2"/>""",
        Mark.Rest => """<path fill="#ea713d" stroke="#ffbc65" stroke-width="1.4" d="M12 1q8 7 7 12l2-3q1 9-9 9Q2 18 5 7l3 4Z"/><path fill="#fff3a1" stroke="none" d="M12 8q8 10 0 10-6 0 0-10Z"/><path stroke="#c99b71" d="m4 19 15 3M5 22l15-3"/>""",
        Mark.Treasure => """<path fill="#aa682b" stroke="#ffda75" stroke-width="1.6" d="M2 20V9q0-5 5-5h10q5 0 5 5v11Zm0-10h20M6 5v14M18 5v14"/><path stroke="#fff4ae" d="M11 10h2v4h-2Z"/>""",
        Mark.Shop => """<path fill="#305e55" stroke="#8cd9b2" stroke-width="1.7" d="M4 10v11h16V10M2 10l3-7h14l3 7q-3 4-6 0-4 4-8 0-3 4-6 0ZM9 4l-1 6m7-6 1 6"/><path stroke="#f7d58d" d="M10 20v-5h4v5"/>""",
        Mark.Down => """<path d="m5 9 7 7 7-7"/>""",
        Mark.Right => """<path d="m9 5 7 7-7 7"/>""",
        Mark.Check => """<path fill="#f7d281" stroke="none" d="m12 1 10 11-10 11L2 12Z"/><path stroke="#153442" d="m8 12 3 3 5-6"/>""",
        _ => """
            <circle cx="12" cy="12" r="10" fill="#183440" stroke="#60543e" stroke-width=".65"/>
            <path fill="#4c828a" stroke="#f3c775" stroke-width="1.2" d="M7 4h10c0 5-4 6-4 8s4 3 4 8H7c0-5 4-6 4-8S7 9 7 4Z"/>
            <path fill="#ffe19b" stroke="none" d="M8.7 7h6.6L12 11Zm-.6 12 3.9-4 3.9 4Z"/>
            <path stroke="#ffe2a1" stroke-width="1.6" d="M6 4h12M6 20h12"/>
            <path stroke="#ffe2a1" stroke-width=".65" d="M12 11v3M3 12h2m14 0h2"/>
            """
    };

    // Game objects keep their native art. Navigation uses the distinct PreviousPlan glyphs.
    internal static Texture2D? Native(Mark mark)
    {
        const string ui="res://images/atlases/ui_atlas.sprites/";
        const string top=ui+"top_bar/";
        const string history="res://images/ui/run_history/";
        if(mark==Mark.Hourglass)return DefeatPanel.Hourglass();
        var path=mark switch{
            Mark.Coin=>top+"top_bar_gold.tres",
            Mark.Map=>top+"top_bar_map.tres",
            Mark.Stairs or Mark.Door=>top+"top_bar_floor.tres",
            Mark.Sword=>history+"monster.png",
            Mark.Choice=>history+"event.png",
            Mark.History=>top+"timer_icon.tres",
            Mark.Card=>top+"top_bar_deck.tres",
            Mark.Flask=>"res://images/packed/potions/potion_placeholder.png",
            _=>null
        };
        return path!=null && ResourceLoader.Exists(path)?ResourceLoader.Load<Texture2D>(path):null;
    }

    internal static Texture2D? Get(Mark mark, int size=22)
    {
        if(Cache.TryGetValue((mark,size),out var icon)) return icon;
        var transform=mark==Mark.Redo ? "translate(24 0) scale(-1 1)" : "translate(0 0)";
        var svg=$"""<svg xmlns="http://www.w3.org/2000/svg" width="{size}" height="{size}" viewBox="0 0 24 24"><g transform="{transform}" fill="none" stroke="#e7c17b" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round">{Art(mark)}</g></svg>""";
        using var image=new Image();
        if(image.LoadSvgFromString(svg,3)!=Error.Ok) return null;
        image.Resize(size,size,Image.Interpolation.Lanczos);
        return Cache[(mark,size)]=ImageTexture.CreateFromImage(image);
    }

    // Saved floor names retain the language in use when the room was entered.
    static readonly Lazy<Dictionary<string,Mark>> FloorNames = new(() => {
        var names=new Dictionary<string,Mark>(StringComparer.Ordinal);
        var kinds=new Dictionary<string,Mark> {
            ["combat"]=Mark.Sword, ["boss"]=Mark.Boss, ["elite"]=Mark.Elite,
            ["shop"]=Mark.Shop, ["treasure"]=Mark.Treasure, ["rest"]=Mark.Rest,
            ["start_map"]=Mark.Map, ["room"]=Mark.Door
        };
        foreach(var lang in new[]{"eng","zhs","zht","jpn","kor"}){
            var texts=new Dictionary<string,string>();
            UndoText.LoadLanguageFile(lang,texts,false);
            foreach(var (key,mark) in kinds)
                if(texts.TryGetValue(key,out var text))names[text.Trim()]=mark;
        }
        return names;
    });
    static readonly Dictionary<(Mark,bool),Texture2D> FloorIcons=new();
    internal static void SetFloor(Button button,string name,bool open){
        var label=name[(name.IndexOf('·')+1)..].Trim();
        var mark=FloorNames.Value.GetValueOrDefault(label,Mark.Choice);
        var arrow=open?Mark.Down:Mark.Right;
        if(!FloorIcons.TryGetValue((mark,open),out var icon)){
            var svg=$"""<svg xmlns="http://www.w3.org/2000/svg" width="44" height="24" viewBox="0 0 44 24"><g fill="none" stroke="#e7c17b" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><g transform="translate(0 3) scale(.75)">{Art(arrow)}</g><g transform="translate(20 0)">{Art(mark)}</g></g></svg>""";
            using var image=new Image();
            if(image.LoadSvgFromString(svg,3)!=Error.Ok){Set(button,arrow,18);return;}
            image.Resize(44,24,Image.Interpolation.Lanczos);
            FloorIcons[(mark,open)]=icon=ImageTexture.CreateFromImage(image);
        }
        button.Icon=icon;
        button.IconAlignment=HorizontalAlignment.Left;
        button.AddThemeConstantOverride("icon_max_width",44);
        button.AddThemeConstantOverride("h_separation",7);
    }

    internal static void Set(Button b, Mark mark, int size=22)
    {
        b.Icon=Get(mark,size)??Native(mark);
        b.AddThemeConstantOverride("icon_max_width",size);
        b.IconAlignment=mark==Mark.Redo ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        b.AddThemeConstantOverride("h_separation",5);
        b.AddThemeColorOverride("icon_disabled_color",new Color("9aa7b088"));
    }
}
