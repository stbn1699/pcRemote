using System.Diagnostics;
using System.Windows.Automation;
using PcRemote.Desktop.Input;
using PcRemote.Desktop.WindowSwitcher;

namespace PcRemote.Desktop.Apps;

/// <summary>
/// Trouve un site ouvert dans un navigateur (fenêtre ou onglet) et le met au premier plan,
/// ou l'ouvre dans le navigateur par défaut s'il n'est ouvert nulle part.
/// </summary>
public static class BrowserTabs
{
    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi", "arc", "zen", "librewolf", "waterfox", "floorp",
    };

    /// <summary>Vrai si la fenêtre au premier plan est un navigateur qui affiche le site.</summary>
    public static bool IsForeground(Func<string, bool> matches)
    {
        var hwnd = WindowList.Foreground;
        return matches(WindowList.Title(hwnd)) && IsBrowser(hwnd);
    }

    /// <summary>Met au premier plan l'onglet dont le titre correspond. Faux si aucun onglet ne correspond.</summary>
    public static bool Focus(Func<string, bool> matches)
    {
        if (IsForeground(matches)) return true;

        var browsers = WindowList.Get(max: 40, withIcons: false).Where(w => IsBrowser(w.Handle)).ToList();

        // 1. Le site est l'onglet affiché d'une fenêtre : son titre est dans celui de la fenêtre.
        var window = browsers.FirstOrDefault(w => matches(w.Title));
        if (window is not null) return WindowList.Activate(window.Handle);

        // 2. Le site est dans un onglet en arrière-plan : on cherche dans la barre d'onglets de chaque fenêtre.
        foreach (var w in browsers)
        {
            var tab = FindTab(w.Handle, matches);
            if (tab is null) continue;
            WindowList.Activate(w.Handle);
            SelectTab(tab);
            return true;
        }
        return false;
    }

    /// <summary>Met le site au premier plan s'il est ouvert, sinon l'ouvre dans le navigateur par défaut.</summary>
    public static void FocusOrOpen(Func<string, bool> matches, string url)
    {
        if (Focus(matches)) return;

        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        // Le navigateur ne passe pas toujours devant tout seul : on attend que la page apparaisse pour l'y mettre.
        _ = Task.Run(async () =>
        {
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(500);
                if (IsForeground(matches)) return;
                var window = WindowList.Get(max: 40, withIcons: false).FirstOrDefault(w => matches(w.Title) && IsBrowser(w.Handle));
                if (window is not null) { WindowList.Activate(window.Handle); return; }
            }
        });
    }

    /// <summary>
    /// Donne le focus clavier à un élément de la page affichée au premier plan (ex. le lecteur YouTube, id "movie_player"),
    /// sauf s'il l'a déjà (lui ou un de ses enfants). Ainsi les flèches agissent sur lui au lieu de faire défiler la page.
    /// </summary>
    public static void FocusPageElement(string id)
    {
        try
        {
            // Le focus est déjà dans l'élément ?
            var walker = TreeWalker.ControlViewWalker;
            for (var e = AutomationElement.FocusedElement; e is not null; e = walker.GetParent(e))
            {
                if (e.Current.AutomationId == id) return;
                if (e.Current.ControlType == ControlType.Document) break; // on est remonté jusqu'à la page
            }

            var window = AutomationElement.FromHandle(WindowList.Foreground);
            var target = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
            target?.SetFocus();
        }
        catch (Exception) { /* page en cours de chargement, élément absent... : on envoie la touche quand même */ }
    }

    /// <summary>
    /// Ouvre une adresse à la place de la page du site dans son onglet,
    /// ou dans le navigateur par défaut si le site n'est ouvert nulle part (ou si sa barre d'adresse est introuvable).
    /// </summary>
    public static void OpenInTab(Func<string, bool> matches, string url)
    {
        if (Focus(matches))
        {
            Keyboard.Press(Keyboard.Escape); // sort du plein écran de la vidéo, sinon la barre d'adresse reste cachée
            Thread.Sleep(80);
            if (Navigate(WindowList.Foreground, url)) return;
        }
        FocusOrOpen(_ => false, url); // rien à réutiliser : nouvel onglet
    }

    /// <summary>
    /// Remplit la barre d'adresse de la fenêtre et valide. La valeur est écrite directement dans le champ
    /// (pas de frappe touche par touche, que la saisie automatique du navigateur peut déformer), puis on vérifie
    /// qu'elle est bien en place avant d'appuyer sur Entrée.
    /// </summary>
    public static bool Navigate(IntPtr hwnd, string url)
    {
        try
        {
            var field = FindAddressField(hwnd);
            if (field is null || !field.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern)) return false;
            var value = (ValuePattern)pattern;

            field.SetFocus();
            Thread.Sleep(80);
            value.SetValue(url);
            Thread.Sleep(80);
            if (value.Current.Value != url) return false;

            Keyboard.Press(Keyboard.Enter);
            return true;
        }
        catch (Exception) { return false; }
    }

    /// <summary>Barre d'adresse : le champ de texte modifiable de l'interface du navigateur (pas ceux des pages web).</summary>
    private static AutomationElement? FindAddressField(IntPtr hwnd)
    {
        var walker = TreeWalker.ControlViewWalker;
        var queue = new Queue<AutomationElement>();
        queue.Enqueue(AutomationElement.FromHandle(hwnd));
        var visited = 0;

        // Parcours en largeur : la barre d'adresse est près de la racine, bien avant les champs des pages web.
        while (queue.Count > 0 && visited++ < 3000)
        {
            var element = queue.Dequeue();
            var current = element.Current;
            if (current.ControlType == ControlType.Edit && IsAddressField(current)
                && element.TryGetCurrentPattern(ValuePattern.Pattern, out var p) && !((ValuePattern)p).Current.IsReadOnly)
                return element;

            for (var child = walker.GetFirstChild(element); child is not null; child = walker.GetNextSibling(child))
                queue.Enqueue(child);
        }
        return null; // jamais un autre champ (ex. la recherche de la page) : on ouvrira plutôt un nouvel onglet
    }

    /// <summary>
    /// Chrome, Edge, Brave : « Barre d'adresse et de recherche » ; Firefox : « Rechercher ou saisir une adresse » ;
    /// Vivaldi : id "urlFieldInput" ; en anglais : « Address and search bar »...
    /// </summary>
    private static bool IsAddressField(AutomationElement.AutomationElementInformation e)
    {
        return e.AutomationId == "urlFieldInput"
            || e.Name.Contains("adresse", StringComparison.OrdinalIgnoreCase)
            || e.Name.Contains("address", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBrowser(IntPtr hwnd) => WindowList.ProcessName(hwnd) is { } name && Browsers.Contains(name);

    /// <summary>
    /// Parcourt l'interface du navigateur pour trouver l'onglet. Parcours en largeur : la barre d'onglets est proche
    /// de la racine, on la trouve avant de s'enfoncer dans le contenu des pages. On entre quand même dans les documents :
    /// chez Vivaldi, la barre d'onglets est elle-même une page web.
    /// </summary>
    private static AutomationElement? FindTab(IntPtr hwnd, Func<string, bool> matches)
    {
        try
        {
            var walker = TreeWalker.ControlViewWalker;
            var queue = new Queue<AutomationElement>();
            queue.Enqueue(AutomationElement.FromHandle(hwnd));
            var visited = 0;

            while (queue.Count > 0 && visited++ < 5000)
            {
                var element = queue.Dequeue();
                if (element.Current.ControlType == ControlType.TabItem && matches(element.Current.Name)) return element;

                for (var child = walker.GetFirstChild(element); child is not null; child = walker.GetNextSibling(child))
                    queue.Enqueue(child);
            }
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or ArgumentException
                                      or System.Runtime.InteropServices.COMException) { }
        return null;
    }

    private static void SelectTab(AutomationElement tab)
    {
        try
        {
            if (tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var pattern))
            {
                var selection = (SelectionItemPattern)pattern;
                selection.Select();
                // Le navigateur peut mettre un instant à changer d'onglet (ou ignorer la demande) : on vérifie.
                for (var i = 0; i < 6; i++)
                {
                    if (selection.Current.IsSelected) return;
                    Thread.Sleep(50);
                }
            }
            else if (tab.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke)) { ((InvokePattern)invoke).Invoke(); return; }

            // Dernier recours : un clic sur l'onglet.
            var point = tab.GetClickablePoint();
            Keyboard.Click((int)point.X, (int)point.Y);
        }
        catch (Exception) { /* onglet fermé entre-temps */ }
    }
}
