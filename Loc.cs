using System.Globalization;

namespace ImbotechConsulting.PiExplorer;

/// <summary>
/// Minimal localisation: English, German, Spanish. The setting is "auto" (Windows display language),
/// "en", "de" or "es". Components subscribe to <see cref="Changed"/> to refresh their texts live.
/// </summary>
internal static class Loc
{
    public static readonly string[] Languages = { "en", "de", "es" };

    public static event Action? Changed;

    /// <summary>"auto", "en", "de" or "es" – what the user chose.</summary>
    public static string Setting { get; private set; } = "auto";

    /// <summary>The language actually in use: "en", "de" or "es".</summary>
    public static string Current { get; private set; } = "en";

    public static void Apply(string setting)
    {
        Setting = Languages.Contains(setting) ? setting : "auto";
        Current = Setting == "auto" ? FromWindows() : Setting;
        Changed?.Invoke();
    }

    private static string FromWindows()
    {
        var two = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Languages.Contains(two) ? two : "en";
    }

    public static string T(string key)
    {
        if (!Table.TryGetValue(key, out var v)) return key;
        return v[Array.IndexOf(Languages, Current)];
    }

    public static string T(string key, params object[] args) => string.Format(T(key), args);

    // key -> { English, German, Spanish }
    private static readonly Dictionary<string, string[]> Table = new()
    {
        ["app.title"] = new[] { "PiExplorer – Multi-pane file explorer", "PiExplorer – Datei-Explorer mit mehreren Bereichen", "PiExplorer – Explorador de archivos multipanel" },

        // menu
        ["menu.settings"] = new[] { "Settings", "Einstellungen", "Configuración" },
        ["menu.language"] = new[] { "Language", "Sprache", "Idioma" },
        ["menu.colour"] = new[] { "Color mode", "Farbmodus", "Modo de color" },
        ["colour.system"] = new[] { "System (Windows setting)", "System (Windows-Einstellung)", "Sistema (configuración de Windows)" },
        ["colour.light"] = new[] { "Light", "Hell", "Claro" },
        ["colour.dark"] = new[] { "Dark", "Dunkel", "Oscuro" },
        ["menu.update"] = new[] { "Check for updates…", "Nach Updates suchen…", "Buscar actualizaciones…" },
        ["upd.available"] = new[] { "Version {0} is available (you have {1}).\nDownload and install it now? PiExplorer will restart.", "Version {0} ist verfügbar (Sie haben {1}).\nJetzt herunterladen und installieren? PiExplorer wird neu gestartet.", "La versión {0} está disponible (tiene la {1}).\n¿Descargarla e instalarla ahora? PiExplorer se reiniciará." },
        ["upd.uptodate"] = new[] { "You are using the latest version ({0}).", "Sie verwenden die neueste Version ({0}).", "Está usando la última versión ({0})." },
        ["upd.failed"] = new[] { "Could not update:\n{0}", "Update nicht möglich:\n{0}", "No se pudo actualizar:\n{0}" },
        ["menu.about"] = new[] { "About PiExplorer…", "Über PiExplorer…", "Acerca de PiExplorer…" },
        ["about.version"] = new[] { "Version {0}", "Version {0}", "Versión {0}" },
        ["about.text"] = new[] {
            "PiExplorer is a free hobby project, made just for fun.\nIt comes without any warranty and without support.\nFeel free to use it, but use it at your own risk.",
            "PiExplorer ist ein kostenloses Hobbyprojekt, nur zum Spaß entstanden.\nEs gibt weder eine Garantie noch Support.\nSie dürfen es gerne nutzen, aber auf eigene Verantwortung.",
            "PiExplorer es un proyecto de afición gratuito, hecho solo por diversión.\nNo ofrece garantía ni soporte.\nPuede usarlo libremente, pero bajo su propia responsabilidad." },
        // about box easter eggs (not documented on purpose)
        ["egg.digits.head"] = new[] { "A slice of π:", "Ein Stück π:", "Una porción de π:" },
        ["egg.digits.more"] = new[] { "More digits", "Mehr Stellen", "Más dígitos" },
        ["egg.digits.end"] = new[] { "Still going. Just like π.", "Es geht immer weiter. Genau wie π.", "Y sigue. Igual que π." },
        ["egg.icon.hint"] = new[] { "The π looks like it wants to tell you something…", "Das π sieht aus, als wollte es Ihnen etwas sagen …", "Parece que π quiere decirle algo…" },
        ["egg.icon.secret"] = new[] { "I’ve memorized π to 3.1415926535… but I forgot the rest.", "Ich kenne π auswendig bis 3,1415926535 … den Rest habe ich vergessen.", "Me sé π de memoria hasta 3,1415926535… pero olvidé el resto." },
        ["egg.recite.q"] = new[] { "How many digits of π can you recite?", "Wie viele Stellen von π können Sie aufsagen?", "¿Cuántos dígitos de π puede recitar?" },
        ["egg.recite.sub"] = new[] { "Type a number – or just type the digits.", "Geben Sie eine Zahl ein – oder gleich die Ziffern.", "Escriba un número, o directamente los dígitos." },
        ["egg.recite.go"] = new[] { "Let’s see", "Mal sehen", "A ver" },
        ["egg.recite.right"] = new[] { "{0} decimals, all correct!", "{0} Nachkommastellen, alle richtig!", "¡{0} decimales, todos correctos!" },
        ["egg.recite.wrong"] = new[] { "{0} correct decimals, then you and π went separate ways.", "{0} richtige Nachkommastellen, dann gingen Sie und π getrennte Wege.", "{0} decimales correctos, y luego usted y π tomaron caminos distintos." },
        ["egg.recite.all"] = new[] { "All {0} decimals I know are right. You know more π than I do.", "Alle {0} Stellen, die ich kenne, stimmen. Sie kennen mehr π als ich.", "Los {0} decimales que conozco son correctos. Usted sabe más π que yo." },
        ["egg.recite.huh"] = new[] { "That’s not quite a number – but π is irrational too. No judgement.", "Das ist nicht ganz eine Zahl – aber π ist auch irrational. Kein Urteil.", "Eso no es exactamente un número, pero π también es irracional. Sin juicios." },
        ["egg.c.0"] = new[] { "Zero? Refreshingly honest. π approves.", "Null? Erfrischend ehrlich. π ist einverstanden.", "¿Cero? Qué honestidad. π lo aprueba." },
        ["egg.c.3"] = new[] { "3.14 – the classic. Enough for any pie.", "3,14 – der Klassiker. Reicht für jeden Kuchen.", "3,14: el clásico. Suficiente para cualquier tarta." },
        ["egg.c.10"] = new[] { "Nice! That’s more than most people ever bother with.", "Schön! Das ist mehr, als sich die meisten je merken.", "¡Bien! Es más de lo que la mayoría se molesta en aprender." },
        ["egg.c.39"] = new[] { "Impressive. NASA uses only 15 decimals to navigate spacecraft.", "Beeindruckend. Die NASA navigiert Raumsonden mit nur 15 Nachkommastellen.", "Impresionante. La NASA usa solo 15 decimales para guiar sus naves." },
        ["egg.c.199"] = new[] { "Wow. Do you dream in decimals?", "Wow. Träumen Sie in Nachkommastellen?", "Vaya. ¿Sueña usted con decimales?" },
        ["egg.c.max"] = new[] { "Okay, show-off. (The world record is over 70,000 digits.)", "Okay, Angeber. (Der Weltrekord liegt bei über 70.000 Stellen.)", "Vale, fanfarrón. (El récord mundial supera los 70.000 dígitos.)" },
        ["egg.piday"] = new[] { "Happy π Day!", "Fröhlichen π-Tag!", "¡Feliz Día de π!" },
        ["egg.piday.sub"] = new[] { "March 14 – 3/14. A perfect day for pie.", "14. März – 3/14. Ein perfekter Tag für Kuchen.", "14 de marzo: 3/14. El día perfecto para una tarta." },
        ["egg.circle.go"] = new[] { "Take me in circles", "Einmal im Kreis, bitte", "Llévame en círculos" },
        ["egg.circle.done"] = new[] { "You’ve gone 2π. Worth the trip.", "Sie haben 2π zurückgelegt. Die Reise hat sich gelohnt.", "Ha recorrido 2π. Valió la pena el viaje." },
        ["egg.secret.head"] = new[] { "π has hidden something in its digits:", "π hat etwas in seinen Ziffern versteckt:", "π ha escondido algo entre sus dígitos:" },
        ["egg.secret.hint"] = new[] { "Hint: 01 = A, 02 = B, … 26 = Z, and 00 is a space.", "Tipp: 01 = A, 02 = B, … 26 = Z, und 00 ist ein Leerzeichen.", "Pista: 01 = A, 02 = B, … 26 = Z, y 00 es un espacio." },
        ["egg.secret.reveal"] = new[] { "I give up – show me", "Ich gebe auf – zeig es mir", "Me rindo, muéstramelo" },
        ["egg.secret.msg"] = new[] { "KEEP EXPLORING", "WEITER ENTDECKEN", "SIGUE EXPLORANDO" },
        ["lang.auto"] = new[] { "Automatic (Windows language)", "Automatisch (Windows-Sprache)", "Automático (idioma de Windows)" },

        // profiles
        ["menu.profiles"] = new[] { "Profiles", "Profile", "Perfiles" },
        ["prof.save"] = new[] { "Save current panes as profile…", "Aktuelle Bereiche als Profil speichern…", "Guardar paneles actuales como perfil…" },
        ["prof.none"] = new[] { "(no saved profiles)", "(keine gespeicherten Profile)", "(sin perfiles guardados)" },
        ["prof.update"] = new[] { "Update profile with current panes", "Profil mit aktuellen Bereichen aktualisieren", "Actualizar perfil con los paneles actuales" },
        ["prof.confirmupdate"] = new[] { "Replace profile '{0}' with the current panes?", "Profil „{0}“ durch die aktuellen Bereiche ersetzen?", "¿Reemplazar el perfil «{0}» con los paneles actuales?" },
        ["prof.delete"] = new[] { "Delete profile", "Profil löschen", "Eliminar perfil" },
        ["prof.name"] = new[] { "Profile name:", "Profilname:", "Nombre del perfil:" },
        ["prof.confirmdelete"] = new[] { "Delete profile '{0}'?", "Profil „{0}“ löschen?", "¿Eliminar el perfil «{0}»?" },
        ["prof.confirmoverwrite"] = new[] { "Profile '{0}' already exists. Overwrite it?", "Das Profil „{0}“ existiert bereits. Überschreiben?", "El perfil «{0}» ya existe. ¿Sobrescribirlo?" },
        ["btn.cancel"] = new[] { "Cancel", "Abbrechen", "Cancelar" },

        // toolbar
        ["tb.newpane"] = new[] { "New pane (Ctrl+T)", "Neuer Bereich (Strg+T)", "Nuevo panel (Ctrl+T)" },
        ["tb.closepane"] = new[] { "Close pane (Ctrl+W)", "Bereich schließen (Strg+W)", "Cerrar panel (Ctrl+W)" },
        ["tb.copy"] = new[] { "Copy → other pane (F5)", "Kopieren → anderer Bereich (F5)", "Copiar → otro panel (F5)" },
        ["tb.move"] = new[] { "Move → other pane (F6)", "Verschieben → anderer Bereich (F6)", "Mover → otro panel (F6)" },
        ["tb.newfolder"] = new[] { "New folder (F7)", "Neuer Ordner (F7)", "Nueva carpeta (F7)" },
        ["tb.delete"] = new[] { "Delete (Del)", "Löschen (Entf)", "Eliminar (Supr)" },
        ["tb.terminal"] = new[] { "Open Terminal", "Terminal öffnen", "Abrir terminal" },
        ["tb.preview"] = new[] { "Preview pane", "Vorschaubereich", "Panel de vista previa" },
        ["msg.nopreview"] = new[] { "No preview available", "Keine Vorschau verfügbar", "Vista previa no disponible" },
        ["tb.foldersnew"] = new[] { "Folders open in new pane", "Ordner in neuem Bereich öffnen", "Abrir carpetas en un panel nuevo" },
        ["tb.equalwidths"] = new[] { "Equal pane widths", "Gleiche Bereichsbreiten", "Igualar ancho de paneles" },
        ["tb.hidden"] = new[] { "Show hidden", "Versteckte anzeigen", "Mostrar ocultos" },

        // messages
        ["msg.selectfirst"] = new[] { "Select one or more files or folders first.", "Wählen Sie zuerst eine oder mehrere Dateien oder Ordner aus.", "Seleccione primero uno o más archivos o carpetas." },
        ["msg.needsecond"] = new[] { "Open a second pane first (Ctrl+T).", "Öffnen Sie zuerst einen zweiten Bereich (Strg+T).", "Abra primero un segundo panel (Ctrl+T)." },
        ["msg.targetpc"] = new[] { "The target pane shows 'This PC'. Open a folder there first.", "Der Zielbereich zeigt „Dieser PC“. Öffnen Sie dort zuerst einen Ordner.", "El panel de destino muestra «Este equipo». Abra primero una carpeta allí." },
        ["err.nofolder"] = new[] { "Cannot find folder:\n{0}", "Ordner nicht gefunden:\n{0}", "No se encuentra la carpeta:\n{0}" },
        ["err.badname"] = new[] { "Invalid characters in name.", "Ungültige Zeichen im Namen.", "Caracteres no válidos en el nombre." },
        ["path.copytip"] = new[] { "Click to copy the path", "Klicken, um den Pfad zu kopieren", "Haga clic para copiar la ruta" },
        ["path.copied"] = new[] { "Path copied to clipboard", "Pfad in die Zwischenablage kopiert", "Ruta copiada al portapapeles" },
        ["rename.title"] = new[] { "Rename", "Umbenennen", "Cambiar nombre" },

        // pane
        ["pane.back"] = new[] { "Back (Alt+Left)", "Zurück (Alt+Links)", "Atrás (Alt+Izquierda)" },
        ["pane.up"] = new[] { "Up one folder (Backspace)", "Eine Ebene nach oben (Rücktaste)", "Subir una carpeta (Retroceso)" },
        ["pane.refresh"] = new[] { "Refresh", "Aktualisieren", "Actualizar" },
        ["pane.dup"] = new[] { "Duplicate this pane", "Diesen Bereich duplizieren", "Duplicar este panel" },
        ["pane.grip"] = new[] { "Drag to move this pane to another position\nDouble-click to name it", "Ziehen, um diesen Bereich zu verschieben\nDoppelklicken, um ihn zu benennen", "Arrastre para mover este panel a otra posición\nDoble clic para ponerle nombre" },
        ["pane.name"] = new[] { "Name this pane…", "Bereich benennen…", "Poner nombre al panel…" },
        ["pane.unname"] = new[] { "Remove pane name", "Bereichsnamen entfernen", "Quitar nombre del panel" },
        ["pane.closeright"] = new[] { "Close all panes to the right", "Alle Bereiche rechts schließen", "Cerrar todos los paneles a la derecha" },
        ["pane.closeothers"] = new[] { "Close all but this pane", "Alle anderen Bereiche schließen", "Cerrar todos menos este panel" },
        ["pane.nametitle"] = new[] { "Pane name", "Bereichsname", "Nombre del panel" },
        ["pane.namelabel"] = new[] { "Name (leave empty for none):", "Name (leer lassen für keinen):", "Nombre (dejar vacío para ninguno):" },
        ["col.name"] = new[] { "Name", "Name", "Nombre" },
        ["col.size"] = new[] { "Size", "Größe", "Tamaño" },
        ["col.modified"] = new[] { "Modified", "Geändert am", "Modificado" },
        ["size.free"] = new[] { "free", "frei", "libres" },
        ["thispc"] = new[] { "This PC", "Dieser PC", "Este equipo" },
        ["status.items"] = new[] { "{0} items", "{0} Elemente", "{0} elementos" },
        ["status.sel"] = new[] { "{0} selected", "{0} ausgewählt", "{0} seleccionados" },
        ["newfolder"] = new[] { "New folder", "Neuer Ordner", "Nueva carpeta" },

        // context menu
        ["ctx.open"] = new[] { "Open", "Öffnen", "Abrir" },
        ["ctx.openhere"] = new[] { "Open folder in this pane", "Ordner in diesem Bereich öffnen", "Abrir carpeta en este panel" },
        ["ctx.opennew"] = new[] { "Open in new pane", "In neuem Bereich öffnen", "Abrir en un panel nuevo" },
        ["ctx.clipcopy"] = new[] { "Copy   Ctrl+C", "Kopieren   Strg+C", "Copiar   Ctrl+C" },
        ["ctx.clipcut"] = new[] { "Cut   Ctrl+X", "Ausschneiden   Strg+X", "Cortar   Ctrl+X" },
        ["ctx.paste"] = new[] { "Paste   Ctrl+V", "Einfügen   Strg+V", "Pegar   Ctrl+V" },
        ["ctx.copy"] = new[] { "Copy to other pane   F5", "In anderen Bereich kopieren   F5", "Copiar al otro panel   F5" },
        ["ctx.move"] = new[] { "Move to other pane   F6", "In anderen Bereich verschieben   F6", "Mover al otro panel   F6" },
        ["ctx.rename"] = new[] { "Rename   F2", "Umbenennen   F2", "Cambiar nombre   F2" },
        ["ctx.delete"] = new[] { "Delete   Del", "Löschen   Entf", "Eliminar   Supr" },
        ["ctx.newfolder"] = new[] { "New folder   F7", "Neuer Ordner   F7", "Nueva carpeta   F7" },
        ["ctx.pin"] = new[] { "Pin to favorites", "An Favoriten anheften", "Anclar a favoritos" },
        ["ctx.unpin"] = new[] { "Unpin from favorites", "Von Favoriten lösen", "Quitar de favoritos" },

        // navigation pane
        ["nav.header"] = new[] { "Navigation", "Navigation", "Navegación" },
        ["nav.pin"] = new[] { " Pin current folder", " Aktuellen Ordner anheften", " Anclar carpeta actual" },
        ["nav.home"] = new[] { "Home", "Start", "Inicio" },
        ["nav.gallery"] = new[] { "Gallery", "Galerie", "Galería" },
        ["nav.pinned"] = new[] { "Pinned", "Angeheftet", "Anclado" },
        ["nav.locations"] = new[] { "Locations", "Orte", "Ubicaciones" },
        ["nav.thispctip"] = new[] { "Drives and libraries", "Laufwerke und Bibliotheken", "Unidades y bibliotecas" },
        ["lib.desktop"] = new[] { "Desktop", "Desktop", "Escritorio" },
        ["lib.documents"] = new[] { "Documents", "Dokumente", "Documentos" },
        ["lib.downloads"] = new[] { "Downloads", "Downloads", "Descargas" },
        ["lib.music"] = new[] { "Music", "Musik", "Música" },
        ["lib.pictures"] = new[] { "Pictures", "Bilder", "Imágenes" },
        ["lib.videos"] = new[] { "Videos", "Videos", "Vídeos" },
        ["drive.network"] = new[] { "Network drive", "Netzlaufwerk", "Unidad de red" },
        ["drive.local"] = new[] { "Local Disk", "Lokaler Datenträger", "Disco local" },
        ["drive.generic"] = new[] { "Drive", "Laufwerk", "Unidad" },
        ["drive.offline"] = new[] { "Not available", "Nicht verfügbar", "No disponible" },
        ["err.driveoffline"] = new[] { "The drive {0} is not available (disconnected or not ready).", "Das Laufwerk {0} ist nicht verfügbar (getrennt oder nicht bereit).", "La unidad {0} no está disponible (desconectada o no preparada)." },
    };
}
