using System.Drawing;

namespace Corral.Ui;

public static class Phrases
{
    private static readonly string[] Order = ["en", "ru", "de", "es", "fr", "zh"];
    private static int _index;

    static Phrases()
    {
        foreach (var pair in Lines)
        {
            if (pair.Value.Length != Order.Length)
                throw new InvalidOperationException(pair.Key);
        }
    }

    public static string Language { get; private set; } = "en";

    public static string UiFont { get; private set; } = "Segoe UI";

    public static IReadOnlyList<(string Code, string Name)> Choices { get; } =
    [
        ("en", "English"),
        ("ru", "Русский"),
        ("de", "Deutsch"),
        ("es", "Español"),
        ("fr", "Français"),
        ("zh", "中文")
    ];

    public static void Use(string? code)
    {
        Language = Normalize(code);
        _index = Array.IndexOf(Order, Language);
        if (_index < 0) _index = 0;
        UiFont = ResolveFont();
    }

    private static string ResolveFont()
    {
        if (Language != "zh") return "Segoe UI";
        using var font = new Font("Microsoft YaHei UI", 10f);
        return string.Equals(font.Name, "Microsoft YaHei UI", StringComparison.OrdinalIgnoreCase)
            ? "Microsoft YaHei UI"
            : "Segoe UI";
    }

    public static string Normalize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "en";
        var token = code.Trim().ToLowerInvariant();
        if (token.StartsWith("zh", StringComparison.Ordinal)) return "zh";
        return Array.IndexOf(Order, token) >= 0 ? token : "en";
    }

    public static string Get(string key) =>
        Lines.TryGetValue(key, out var line) ? line[_index] : key;

    private static readonly Dictionary<string, string[]> Lines = new(StringComparer.Ordinal)
    {
        ["settings.subtitle"] =
        [
            "Areas sit behind the desktop icons. Right-drag empty space to create one.",
            "Области лежат под значками рабочего стола. Протяните правой кнопкой по пустому месту, чтобы создать область.",
            "Bereiche liegen hinter den Desktopsymbolen. Ziehen Sie mit der rechten Taste über eine freie Stelle, um einen Bereich zu erstellen.",
            "Las áreas quedan detrás de los iconos del escritorio. Arrastre con el botón derecho sobre un hueco vacío para crear una.",
            "Les zones se placent derrière les icônes du bureau. Faites glisser le bouton droit sur un espace vide pour en créer une.",
            "区域位于桌面图标后面。在空白处按住右键拖动即可新建。"
        ],
        ["settings.general"] = ["General", "Общее", "Allgemein", "General", "Général", "常规"],
        ["settings.look"] = ["Appearance", "Вид", "Darstellung", "Aspecto", "Apparence", "外观"],
        ["settings.behavior"] = ["Behavior", "Поведение", "Verhalten", "Comportamiento", "Comportement", "行为"],
        ["settings.language"] = ["Language", "Язык", "Sprache", "Idioma", "Langue", "语言"],
        ["settings.dark"] = ["Dark theme", "Тёмная тема", "Dunkles Thema", "Tema oscuro", "Thème sombre", "深色主题"],
        ["settings.darkHint"] =
        [
            "Settings, dialogs, menus, and the Manual. Area colors stay as they are. The change applies at once.",
            "Настройки, диалоги, меню и руководство. Цвет областей не меняется. Смена применяется сразу.",
            "Einstellungen, Dialoge, Menüs und das Handbuch. Die Farben der Bereiche bleiben. Die Änderung gilt sofort.",
            "Configuración, diálogos, menús y el manual. Los colores de las áreas no cambian. El cambio se aplica al momento.",
            "Réglages, boîtes de dialogue, menus et le guide. Les couleurs des zones restent. Le changement s’applique tout de suite.",
            "设置、对话框、菜单和手册。区域颜色保持不变。更改会立即生效。"
        ],
        ["settings.startup"] =
        [
            "Start with Windows",
            "Запускать вместе с Windows",
            "Mit Windows starten",
            "Iniciar con Windows",
            "Démarrer avec Windows",
            "随 Windows 启动"
        ],
        ["settings.shape"] = ["Corner shape", "Форма углов", "Eckenform", "Forma de las esquinas", "Forme des coins", "圆角"],
        ["settings.shapeHint"] =
        [
            "Settings apply one shape to every icon area. A theme in one area's Color and opacity window can set that area's own corners. Folder windows stay rectangular. Changes apply at once.",
            "В настройках одна форма для всех областей со значками. Тема в окне «Цвет и прозрачность» одной области может задать углы только ей. Окна папок остаются прямоугольными. Смена применяется сразу.",
            "Die Einstellungen geben jedem Symbolbereich dieselbe Form. Ein Thema im Fenster Farbe und Deckkraft eines Bereichs kann dessen eigene Ecken setzen. Ordnerfenster bleiben rechteckig. Die Änderung gilt sofort.",
            "Configuración aplica una forma a cada área de iconos. Un tema en la ventana Color y opacidad de un área puede fijar solo sus esquinas. Las ventanas de carpeta siguen rectangulares. El cambio se aplica al momento.",
            "Réglages appliquent une forme à chaque zone d’icônes. Un thème dans la fenêtre Couleur et opacité d’une zone peut fixer ses propres coins. Les fenêtres de dossier restent rectangulaires. Le changement s’applique tout de suite.",
            "设置里的形状会应用到每个图标区域。一个区域的「颜色和不透明度」窗口里的主题可以只改这个区域的圆角。文件夹窗口保持矩形。更改会立即生效。"
        ],
        ["settings.themes"] = ["Themes", "Темы", "Themen", "Temas", "Thèmes", "主题"],
        ["settings.themesHint"] =
        [
            "Sets color, opacity, border, and corners for every area at once. Folder windows take the color and border, not the opacity, and stay rectangular. Changing one of these later clears the highlight.",
            "Сразу задаёт цвет, непрозрачность, рамку и углы всем областям. Окна папок берут цвет и рамку, но не непрозрачность, и остаются прямоугольными. Если потом изменить что-то одно, подсветка гаснет.",
            "Setzt Farbe, Deckkraft, Rahmen und Ecken für jeden Bereich auf einmal. Ordnerfenster übernehmen Farbe und Rahmen, nicht die Deckkraft, und bleiben rechteckig. Eine einzelne Änderung löscht die Markierung.",
            "Fija a la vez color, opacidad, borde y esquinas de cada área. Las ventanas de carpeta toman el color y el borde, no la opacidad, y siguen rectangulares. Un cambio suelto apaga el resalte.",
            "Fixe d’un coup couleur, opacité, bordure et coins de chaque zone. Les fenêtres de dossier prennent la couleur et la bordure, pas l’opacité, et restent rectangulaires. Un changement isolé enlève la surbrillance.",
            "一次设定每个区域的颜色、不透明度、边框和圆角。文件夹窗口只采用颜色和边框，不采用不透明度，并保持矩形。之后单独改一项会取消高亮。"
        ],
        ["theme.tide"] = ["Tide", "Прилив", "Gezeiten", "Marea", "Marée", "潮汐"],
        ["theme.grove"] = ["Grove", "Роща", "Hain", "Arboleda", "Bosquet", "树林"],
        ["theme.amber"] = ["Amber", "Янтарь", "Bernstein", "Ámbar", "Ambre", "琥珀"],
        ["theme.dusk"] = ["Dusk", "Сумерки", "Dämmerung", "Anochecer", "Crépuscule", "黄昏"],
        ["theme.slate"] = ["Slate", "Сланец", "Schiefer", "Pizarra", "Ardoise", "石板"],
        ["theme.berry"] = ["Berry", "Ягода", "Beere", "Baya", "Baie", "浆果"],
        ["theme.ink"] = ["Ink", "Чернила", "Tinte", "Tinta", "Encre", "墨"],
        ["theme.lagoon"] = ["Lagoon", "Лагуна", "Lagune", "Laguna", "Lagon", "泻湖"],
        ["theme.moss"] = ["Moss", "Мох", "Moos", "Musgo", "Mousse", "苔藓"],
        ["theme.clay"] = ["Clay", "Глина", "Ton", "Arcilla", "Argile", "陶土"],
        ["theme.night"] = ["Night", "Ночь", "Nacht", "Noche", "Nuit", "夜"],
        ["theme.plum"] = ["Plum", "Слива", "Pflaume", "Ciruela", "Prune", "李子"],
        ["settings.round"] =
        [
            "Strongly rounded",
            "Сильно скруглённые",
            "Stark abgerundet",
            "Muy redondeadas",
            "Très arrondis",
            "大圆角"
        ],
        ["settings.soft"] =
        [
            "Slightly rounded",
            "Слегка скруглённые",
            "Leicht abgerundet",
            "Ligeramente redondeadas",
            "Légèrement arrondis",
            "小圆角"
        ],
        ["settings.square"] = ["Square corners", "Прямые углы", "Eckig", "Esquinas rectas", "Angles droits", "直角"],
        ["settings.opacity"] =
        [
            "Area opacity",
            "Непрозрачность областей",
            "Deckkraft der Bereiche",
            "Opacidad de las áreas",
            "Opacité des zones",
            "区域不透明度"
        ],
        ["settings.opacityHint"] =
        [
            "Icon areas, including ones already created. This slider does not change folder windows. The title stays denser than the area.",
            "Для областей со значками, включая уже созданные. Этот ползунок не меняет окна папок. Заголовок плотнее самой области.",
            "Für Symbolbereiche, auch bereits vorhandene. Dieser Regler ändert keine Ordnerfenster. Der Titel bleibt deckender als die Fläche.",
            "Para las áreas de iconos, incluidas las ya creadas. Este control no cambia las ventanas de carpeta. El título queda más denso que el área.",
            "Pour les zones d’icônes, y compris celles déjà créées. Ce curseur ne change pas les fenêtres de dossier. Le titre reste plus dense que la zone.",
            "作用于图标区域，包括已经创建的。此滑块不改变文件夹窗口。标题比区域更不透明。"
        ],
        ["settings.color"] = ["Area color", "Цвет областей", "Bereichsfarbe", "Color de las áreas", "Couleur des zones", "区域颜色"],
        ["settings.colorHint"] =
        [
            "One color for icon areas and folder windows. Changes apply at once.",
            "Один цвет для областей со значками и окон папок. Смена применяется сразу.",
            "Eine Farbe für Symbolbereiche und Ordnerfenster. Die Änderung gilt sofort.",
            "Un color para las áreas de iconos y las ventanas de carpeta. El cambio se aplica al momento.",
            "Une couleur pour les zones d’icônes et les fenêtres de dossier. Le changement s’applique tout de suite.",
            "图标区域和文件夹窗口使用同一种颜色。更改会立即生效。"
        ],
        ["settings.customColor"] =
        [
            "Custom color…",
            "Свой цвет…",
            "Eigene Farbe…",
            "Color personalizado…",
            "Couleur personnalisée…",
            "自定义颜色…"
        ],
        ["settings.border"] = ["Border", "Рамка", "Rahmen", "Borde", "Bordure", "边框"],
        ["settings.rollup"] =
        [
            "Roll up when the pointer leaves",
            "Сворачивать, когда курсор уходит с окна",
            "Einklappen, wenn der Zeiger das Fenster verlässt",
            "Contraer cuando el puntero sale de la ventana",
            "Réduire quand le pointeur quitte la fenêtre",
            "指针离开窗口时收起"
        ],
        ["settings.rollupHint"] =
        [
            "The window opens again when the pointer is on its title.",
            "Окно снова открывается, когда курсор на заголовке.",
            "Es öffnet sich wieder, wenn der Zeiger auf dem Titel liegt.",
            "Vuelve a abrirse cuando el puntero está sobre el título.",
            "Elle se rouvre quand le pointeur est sur le titre.",
            "指针放在标题上时会再次展开。"
        ],
        ["settings.fade"] =
        [
            "Lighten when the pointer is outside",
            "Светлеть, когда курсор снаружи",
            "Aufhellen, wenn der Zeiger draußen ist",
            "Aclarar cuando el puntero está fuera",
            "Éclaircir quand le pointeur est dehors",
            "指针在外面时变浅"
        ],
        ["settings.fadeHint"] =
        [
            "Icon areas and folder windows. The title stays denser. Moving the pointer over a window restores its color.",
            "Области со значками и окна папок. Заголовок остаётся плотнее. Наведение возвращает цвет.",
            "Symbolbereiche und Ordnerfenster. Der Titel bleibt deckender. Beim Zeigen kehrt die Farbe zurück.",
            "Áreas de iconos y ventanas de carpeta. El título queda más denso. Al pasar el puntero vuelve el color.",
            "Zones d’icônes et fenêtres de dossier. Le titre reste plus dense. Le survol rend la couleur.",
            "图标区域和文件夹窗口。标题保持更深。移到窗口上会恢复颜色。"
        ],
        ["settings.done"] = ["Done", "Готово", "Fertig", "Listo", "Terminé", "完成"],
        ["menu.newArea"] = ["New area", "Новая область", "Neuer Bereich", "Nueva área", "Nouvelle zone", "新建区域"],
        ["menu.newPortal"] =
        [
            "New folder window",
            "Новое окно папки",
            "Neues Ordnerfenster",
            "Nueva ventana de carpeta",
            "Nouvelle fenêtre de dossier",
            "新建文件夹窗口"
        ],
        ["menu.showWindows"] = ["Show windows", "Показать окна", "Fenster zeigen", "Mostrar ventanas", "Afficher les fenêtres", "显示窗口"],
        ["menu.hideWindows"] = ["Hide windows", "Скрыть окна", "Fenster ausblenden", "Ocultar ventanas", "Masquer les fenêtres", "隐藏窗口"],
        ["menu.layouts"] = ["Layouts", "Раскладки", "Anordnungen", "Disposiciones", "Dispositions", "布局"],
        ["menu.right"] = ["Right", "Справа", "Rechts", "Derecha", "Droite", "右侧"],
        ["menu.left"] = ["Left", "Слева", "Links", "Izquierda", "Gauche", "左侧"],
        ["menu.topBottom"] = ["Top and bottom", "Сверху и снизу", "Oben und unten", "Arriba y abajo", "Haut et bas", "上下"],
        ["menu.corners"] = ["Four corners", "Четыре угла", "Vier Ecken", "Cuatro esquinas", "Quatre coins", "四角"],
        ["menu.saveLayout"] =
        [
            "Save layout…",
            "Сохранить раскладку…",
            "Anordnung speichern…",
            "Guardar disposición…",
            "Enregistrer la disposition…",
            "保存布局…"
        ],
        ["menu.restore"] =
        [
            "Restore original icon positions",
            "Вернуть исходное расположение значков",
            "Ursprüngliche Symbolpositionen wiederherstellen",
            "Restaurar la posición original de los iconos",
            "Rétablir l’emplacement d’origine des icônes",
            "恢复图标的原始位置"
        ],
        ["menu.rules"] = ["Icon rules…", "Правила для значков…", "Symbolregeln…", "Reglas de iconos…", "Règles des icônes…", "图标规则…"],
        ["rules.hint"] = ["Rules run from top to bottom. The first match wins. Separate patterns with commas. Use * for any text and ? for one character.", "Правила проверяются сверху вниз до первого совпадения. Маски разделяйте запятыми. Звёздочка * означает любой текст, знак ? — один символ.", "Die erste passende Regel von oben gilt. Muster mit Kommas trennen. * steht für beliebigen Text und ? für ein Zeichen.", "Se aplica la primera regla que coincida, de arriba abajo. Separa los patrones con comas. Usa * para cualquier texto y ? para un carácter.", "La première règle correspondante s’applique, de haut en bas. Séparez les motifs par des virgules. * désigne du texte et ? un caractère.", "按从上到下的顺序应用第一条匹配的规则。用英文逗号分隔多个模式。* 表示任意文本，? 表示单个字符。"],
        ["rules.enabled"] = ["On", "Вкл.", "Aktiv", "Activa", "Actif", "启用"],
        ["rules.include"] = ["File name", "Имя файла", "Dateiname", "Nombre de archivo", "Nom du fichier", "文件名"],
        ["rules.exclude"] = ["Except", "Кроме", "Außer", "Excepto", "Sauf", "排除"],
        ["rules.area"] = ["Area", "Область", "Bereich", "Área", "Zone", "区域"],
        ["rules.skip"] = ["Leave in place", "Не перемещать", "Nicht verschieben", "No mover", "Ne pas déplacer", "保持原位"],
        ["rules.add"] = ["Add", "Добавить", "Hinzufügen", "Añadir", "Ajouter", "添加"],
        ["rules.remove"] = ["Remove", "Удалить", "Entfernen", "Eliminar", "Supprimer", "删除"],
        ["rules.up"] = ["↑ Up", "↑ Выше", "↑ Höher", "↑ Subir", "↑ Monter", "↑ 上移"],
        ["rules.down"] = ["↓ Down", "↓ Ниже", "↓ Tiefer", "↓ Bajar", "↓ Descendre", "↓ 下移"],
        ["rules.reset"] = ["Defaults", "По умолчанию", "Standard", "Predeterminadas", "Par défaut", "恢复默认"],
        ["rules.apply"] = ["Also apply to existing icons, including those in areas", "Применить и к существующим значкам, включая значки в областях", "Auch auf vorhandene Symbole in und außerhalb von Bereichen anwenden", "Aplicar también a los iconos existentes, incluidos los de las áreas", "Appliquer aussi aux icônes existantes, y compris dans les zones", "同时应用到已有图标，包括区域内的图标"],
        ["rules.confirm"] = ["Move {0} icons to the following areas? Files stay in their folders.", "Перераспределить значки по областям? Всего значков — {0}. Сами файлы останутся в своих папках.", "{0} Symbole in folgende Bereiche verschieben? Die Dateien bleiben in ihren Ordnern.", "¿Mover {0} iconos a las siguientes áreas? Los archivos permanecerán en sus carpetas.", "Déplacer {0} icônes dans les zones suivantes ? Les fichiers resteront dans leurs dossiers.", "将 {0} 个图标移至以下区域？文件仍保留在原文件夹中。"],
        ["rules.error"] = ["Enter file name patterns without folder paths. For example, *.pdf, *.docx or Screenshot*.", "Введите маски имён файлов без пути к папке. Например, *.pdf, *.docx или Снимок*.", "Dateimuster ohne Ordnerpfad eingeben, etwa *.pdf, *.docx oder Screenshot*.", "Escribe patrones sin rutas de carpetas. Por ejemplo, *.pdf, *.docx o Captura*.", "Saisissez des motifs sans chemin de dossier. Par exemple, *.pdf, *.docx ou Capture*.", "请输入不含文件夹路径的文件名模式。例如 *.pdf, *.docx 或 截图*。"],
        ["rules.confirmOne"] = ["Move 1 icon to this area? The file stays in its folder.", "Переместить один значок в эту область? Файл останется в своей папке.", "Ein Symbol in diesen Bereich verschieben? Die Datei bleibt in ihrem Ordner.", "¿Mover un icono a esta área? El archivo permanecerá en su carpeta.", "Déplacer une icône dans cette zone ? Le fichier restera dans son dossier.", "将 1 个图标移至此区域？文件仍保留在原文件夹中。"],
        ["rules.unavailable"] = ["The desktop is unavailable. Try again in a moment.", "Рабочий стол недоступен. Повторите попытку чуть позже.", "Desktop nicht verfügbar. Versuchen Sie es später erneut.", "Escritorio no disponible. Inténtalo más tarde.", "Bureau indisponible. Réessayez dans un instant.", "桌面不可用，请稍后重试。"],
        ["rules.example"] = ["Examples    *.pdf, *.docx     •     Screenshot*.png     •     *", "Примеры    *.pdf, *.docx     •     Снимок*.png     •     *", "Beispiele    *.pdf, *.docx     •     Screenshot*.png     •     *", "Ejemplos    *.pdf, *.docx     •     Captura*.png     •     *", "Exemples    *.pdf, *.docx     •     Capture*.png     •     *", "示例    *.pdf, *.docx     •     截图*.png     •     *"],
        ["menu.settings"] = ["Settings", "Настройки", "Einstellungen", "Configuración", "Réglages", "设置"],
        ["settings.startupFailed"] = ["Could not change the Windows startup setting.", "Не удалось изменить настройку автозапуска Windows.", "Die Autostart-Einstellung konnte nicht geändert werden.", "No se pudo cambiar el inicio automático con Windows.", "Impossible de modifier le démarrage automatique avec Windows.", "无法更改随 Windows 启动的设置。"],
        ["menu.guide"] = ["Manual", "Руководство", "Handbuch", "Manual", "Guide", "手册"],
        ["menu.exit"] = ["Exit", "Выход", "Beenden", "Salir", "Quitter", "退出"],
        ["menu.rename"] = ["Rename", "Переименовать", "Umbenennen", "Cambiar nombre", "Renommer", "重命名"],
        ["menu.style"] =
        [
            "Color and opacity",
            "Цвет и прозрачность",
            "Farbe und Deckkraft",
            "Color y opacidad",
            "Couleur et opacité",
            "颜色和不透明度"
        ],
        ["menu.sort"] = ["Sort", "Сортировка", "Sortieren", "Ordenar", "Trier", "排序"],
        ["menu.manual"] = ["Manual", "Вручную", "Manuell", "Manual", "Manuel", "手动"],
        ["menu.name"] = ["By name", "По имени", "Nach Name", "Por nombre", "Par nom", "按名称"],
        ["menu.type"] = ["By type", "По типу", "Nach Typ", "Por tipo", "Par type", "按类型"],
        ["menu.date"] = ["By date", "По дате", "Nach Datum", "Por fecha", "Par date", "按日期"],
        ["menu.size"] = ["By size", "По размеру", "Nach Größe", "Por tamaño", "Par taille", "按大小"],
        ["menu.expand"] = ["Expand", "Развернуть", "Ausklappen", "Expandir", "Développer", "展开"],
        ["menu.collapse"] = ["Roll up", "Свернуть", "Einklappen", "Contraer", "Réduire", "收起"],
        ["menu.keep"] = ["Keep on screen", "Не скрывать", "Nicht ausblenden", "No ocultar", "Ne pas masquer", "不隐藏"],
        ["menu.portal"] =
        [
            "Folder window…",
            "Окно папки…",
            "Ordnerfenster…",
            "Ventana de carpeta…",
            "Fenêtre de dossier…",
            "文件夹窗口…"
        ],
        ["menu.close"] = ["Close", "Закрыть", "Schließen", "Cerrar", "Fermer", "关闭"],
        ["dialog.ok"] = ["OK", "ОК", "OK", "Aceptar", "OK", "确定"],
        ["dialog.cancel"] = ["Cancel", "Отмена", "Abbrechen", "Cancelar", "Annuler", "取消"],
        ["dialog.opacity"] = ["Opacity", "Непрозрачность", "Deckkraft", "Opacidad", "Opacité", "不透明度"],
        ["dialog.layoutTitle"] = ["Layout", "Раскладка", "Anordnung", "Disposición", "Disposition", "布局"],
        ["dialog.name"] = ["Name", "Название", "Name", "Nombre", "Nom", "名称"],
        ["dialog.layoutDefault"] = ["My layout", "Моя раскладка", "Meine Anordnung", "Mi disposición", "Ma disposition", "我的布局"],
        ["dialog.fenceTitle"] = ["Area name", "Имя области", "Name des Bereichs", "Nombre del área", "Nom de la zone", "区域名称"],
        ["dialog.restore"] =
        [
            "Put icons back where they were before Corral first started? Areas stay, but they release their icons.",
            "Вернуть значки на места, где они были до первого запуска Corral? Области останутся, но отпустят значки.",
            "Symbole an die Plätze vor dem ersten Start von Corral zurücksetzen? Die Bereiche bleiben, geben die Symbole aber frei.",
            "¿Devolver los iconos adonde estaban antes del primer inicio de Corral? Las áreas se quedan, pero sueltan los iconos.",
            "Remettre les icônes où elles étaient avant le premier lancement de Corral ? Les zones restent, mais lâchent leurs icônes.",
            "把图标放回第一次启动 Corral 之前的位置？区域会保留，但会放开其中的图标。"
        ],
        ["dialog.folder"] =
        [
            "Folder to open",
            "Папка для окна",
            "Ordner für das Fenster",
            "Carpeta de la ventana",
            "Dossier de la fenêtre",
            "要打开的文件夹"
        ],
        ["dialog.folderFallback"] = ["Folder", "Папка", "Ordner", "Carpeta", "Dossier", "文件夹"],
        ["area.name"] = ["Area", "Область", "Bereich", "Área", "Zone", "区域"],
        ["balloon.welcome"] =
        [
            "Right-drag empty desktop to create an area. A short right-click opens the desktop menu. Double-click empty space hides windows; Ctrl+Alt+Space does the same. Ctrl+Alt+D shows them above other windows. Escape ends the view.",
            "Протяните правой кнопкой по пустому столу, чтобы создать область. Короткий щелчок правой кнопкой открывает меню стола. Двойной щелчок по пустому месту прячет окна, Ctrl+Alt+Пробел делает то же самое. Ctrl+Alt+D показывает их поверх остальных окон, Escape выключает показ.",
            "Ziehen Sie mit rechts über den leeren Desktop, um einen Bereich zu erstellen. Ein kurzer Rechtsklick öffnet das Desktopmenü. Ein Doppelklick auf eine freie Stelle blendet Fenster aus, Strg+Alt+Leertaste ebenso. Strg+Alt+D zeigt sie über anderen Fenstern. Escape beendet die Ansicht.",
            "Arrastre con el botón derecho sobre el escritorio vacío para crear un área. Un clic derecho breve abre el menú del escritorio. Doble clic en un hueco oculta las ventanas; Ctrl+Alt+Espacio hace lo mismo. Ctrl+Alt+D las muestra sobre las demás. Escape cierra la vista.",
            "Faites glisser le bouton droit sur le bureau vide pour créer une zone. Un clic droit bref ouvre le menu du bureau. Un double-clic sur un espace vide masque les fenêtres ; Ctrl+Alt+Espace fait de même. Ctrl+Alt+D les montre au-dessus des autres. Échap termine l’affichage.",
            "在空白桌面按住右键拖动可新建区域。短按右键打开桌面菜单。双击空白处隐藏窗口，Ctrl+Alt+空格同样如此。Ctrl+Alt+D 将窗口显示在其他窗口之上。Esc 结束显示。"
        ],
        ["startup.failed"] =
        [
            "Corral failed to start: ",
            "Corral не запустился: ",
            "Corral konnte nicht starten: ",
            "Corral no se inició: ",
            "Corral n’a pas démarré : ",
            "Corral 未能启动："
        ]
    };
}
