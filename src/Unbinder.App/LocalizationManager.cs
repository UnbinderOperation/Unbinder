using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace Unbinder;

public static class LocalizationManager
{
    private static ResourceDictionary? _resources;
    private static ResourceDictionary? _active;
    private static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unbinder", "language.txt");
    private static readonly string[] Languages = ["en", "de", "fr", "es", "pt-BR", "pl", "ja", "zh-CN"];
    private static readonly string[] Keys = ["AppTitle","Tagline","Description","TryDemo","EarlyAccess","Language","GameDirectory","SelectGameDirectory","EngineVersion","Browse","ScanArchives","Library","NoDirectoryScanned","EncryptionNotScanned","TexturePreview","ChooseTextureTooltip","SelectPackageTexture","VirtualFileIndex","SearchVirtualPaths","AllFileTypes","Packages","ExportData","BulkData","Containers","Other","VirtualPath","Type","Extension","OpenAsset","ChooseStaticMesh","PreviewSelectedMesh","ExportTextures","ExportPackageReport","SelectPackageInstruction","ReadySelectDirectory"];
    private static readonly Dictionary<string,string[]> Text = new()
    {
        ["en"] = ["Unbinder","Unreal Engine archive & package explorer","Browse Unreal packages, inspect assets, preview textures and explore static meshes — all from your Windows desktop.","Try Demo","TESTING BUILD","Language","GAME DIRECTORY","Select your Unreal game installation folder...","ENGINE VERSION","Browse...","Scan archives","LIBRARY","No directory scanned","Encryption status: not scanned.","TEXTURE PREVIEW","Choose a texture from the selected package","Select a package containing textures to preview its first texture.","VIRTUAL FILE INDEX","Search virtual paths","All file types","Packages","Export data","Bulk data","Containers","Other","Virtual path","Type","Extension","Open Asset","Choose which static mesh to preview","Preview selected mesh","Export textures...","Export package report...","Select a .uasset or .umap file to inspect its package exports.","Ready. Select a game directory to begin."],
        ["de"] = ["Unbinder","Unreal-Engine-Archiv- und Paket-Explorer","Unreal-Pakete durchsuchen, Assets untersuchen, Texturen anzeigen und statische Meshes erkunden – direkt auf deinem Windows-Desktop.","Demo testen","TESTING BUILD","Sprache","SPIELVERZEICHNIS","Wähle den Installationsordner deines Unreal-Spiels...","ENGINE-VERSION","Durchsuchen...","Archive scannen","BIBLIOTHEK","Kein Verzeichnis gescannt","Verschlüsselungsstatus: nicht gescannt.","TEXTURVORSCHAU","Textur aus dem ausgewählten Paket wählen","Wähle ein Paket mit Texturen, um die erste Textur anzuzeigen.","VIRTUELLER DATEIINDEX","Virtuelle Pfade durchsuchen","Alle Dateitypen","Pakete","Exportdaten","Bulk-Daten","Container","Andere","Virtueller Pfad","Typ","Erweiterung","Asset öffnen","Statisches Mesh zur Vorschau wählen","Ausgewähltes Mesh anzeigen","Texturen exportieren...","Paketbericht exportieren...","Wähle eine .uasset- oder .umap-Datei, um die Paket-Exporte zu untersuchen.","Bereit. Wähle zunächst ein Spielverzeichnis."],
        ["fr"] = ["Unbinder","Explorateur d’archives et de packages Unreal Engine","Parcourez les packages Unreal, inspectez les ressources, prévisualisez les textures et explorez les maillages statiques depuis Windows.","Essayer la démo","TESTING BUILD","Langue","DOSSIER DU JEU","Sélectionnez le dossier d’installation de votre jeu Unreal...","VERSION DU MOTEUR","Parcourir...","Analyser les archives","BIBLIOTHÈQUE","Aucun dossier analysé","État du chiffrement : non analysé.","APERÇU DES TEXTURES","Choisir une texture du package sélectionné","Sélectionnez un package contenant des textures pour afficher la première.","INDEX DES FICHIERS VIRTUELS","Rechercher des chemins virtuels","Tous les types de fichiers","Packages","Données exportées","Données volumineuses","Conteneurs","Autres","Chemin virtuel","Type","Extension","Ouvrir la ressource","Choisir le maillage statique à prévisualiser","Prévisualiser le maillage sélectionné","Exporter les textures...","Exporter le rapport du package...","Sélectionnez un fichier .uasset ou .umap pour inspecter ses exports.","Prêt. Sélectionnez un dossier de jeu pour commencer."],
        ["es"] = ["Unbinder","Explorador de archivos y paquetes de Unreal Engine","Explora paquetes de Unreal, inspecciona recursos, previsualiza texturas y examina mallas estáticas desde Windows.","Probar demo","TESTING BUILD","Idioma","DIRECTORIO DEL JUEGO","Selecciona la carpeta de instalación de tu juego de Unreal...","VERSIÓN DEL MOTOR","Examinar...","Analizar archivos","BIBLIOTECA","No se ha analizado ningún directorio","Estado del cifrado: sin analizar.","VISTA PREVIA DE TEXTURAS","Elige una textura del paquete seleccionado","Selecciona un paquete con texturas para previsualizar la primera.","ÍNDICE DE ARCHIVOS VIRTUAL","Buscar rutas virtuales","Todos los tipos de archivo","Paquetes","Datos exportados","Datos masivos","Contenedores","Otros","Ruta virtual","Tipo","Extensión","Abrir recurso","Elige la malla estática que quieres previsualizar","Previsualizar malla seleccionada","Exportar texturas...","Exportar informe del paquete...","Selecciona un archivo .uasset o .umap para inspeccionar sus exportaciones.","Listo. Selecciona un directorio de juego para comenzar."],
        ["pt-BR"] = ["Unbinder","Explorador de arquivos e pacotes do Unreal Engine","Navegue por pacotes Unreal, inspecione recursos, visualize texturas e explore malhas estáticas no Windows.","Testar demonstração","TESTING BUILD","Idioma","DIRETÓRIO DO JOGO","Selecione a pasta de instalação do seu jogo Unreal...","VERSÃO DA ENGINE","Procurar...","Verificar arquivos","BIBLIOTECA","Nenhum diretório verificado","Status da criptografia: não verificado.","VISUALIZAÇÃO DE TEXTURAS","Escolha uma textura do pacote selecionado","Selecione um pacote com texturas para visualizar a primeira.","ÍNDICE DE ARQUIVOS VIRTUAL","Pesquisar caminhos virtuais","Todos os tipos de arquivo","Pacotes","Dados exportados","Dados em massa","Contêineres","Outros","Caminho virtual","Tipo","Extensão","Abrir recurso","Escolha a malha estática para visualizar","Visualizar malha selecionada","Exportar texturas...","Exportar relatório do pacote...","Selecione um arquivo .uasset ou .umap para inspecionar suas exportações.","Pronto. Selecione um diretório de jogo para começar."],
        ["pl"] = ["Unbinder","Eksplorator archiwów i pakietów Unreal Engine","Przeglądaj pakiety Unreal, analizuj zasoby, podglądaj tekstury i eksploruj statyczne siatki na Windows.","Wypróbuj demo","TESTING BUILD","Język","KATALOG GRY","Wybierz folder instalacyjny gry Unreal...","WERSJA SILNIKA","Przeglądaj...","Skanuj archiwa","BIBLIOTEKA","Nie przeskanowano katalogu","Stan szyfrowania: nie przeskanowano.","PODGLĄD TEKSTUR","Wybierz teksturę z wybranego pakietu","Wybierz pakiet zawierający tekstury, aby wyświetlić pierwszą.","INDEKS PLIKÓW WIRTUALNYCH","Szukaj ścieżek wirtualnych","Wszystkie typy plików","Pakiety","Dane eksportu","Dane masowe","Kontenery","Inne","Ścieżka wirtualna","Typ","Rozszerzenie","Otwórz zasób","Wybierz statyczną siatkę do podglądu","Podgląd wybranej siatki","Eksportuj tekstury...","Eksportuj raport pakietu...","Wybierz plik .uasset lub .umap, aby sprawdzić jego eksporty.","Gotowe. Wybierz katalog gry, aby rozpocząć."],
        ["ja"] = ["Unbinder","Unreal Engine アーカイブ＆パッケージエクスプローラー","Unreal パッケージの閲覧、アセットの調査、テクスチャのプレビュー、スタティックメッシュの確認を Windows 上で行えます。","デモを試す","TESTING BUILD","言語","ゲームディレクトリ","Unreal ゲームのインストールフォルダーを選択...","エンジンバージョン","参照...","アーカイブをスキャン","ライブラリ","ディレクトリ未スキャン","暗号化状態: 未スキャン。","テクスチャプレビュー","選択したパッケージからテクスチャを選択","テクスチャを含むパッケージを選択すると、最初のテクスチャをプレビューできます。","仮想ファイルインデックス","仮想パスを検索","すべてのファイル形式","パッケージ","エクスポートデータ","バルクデータ","コンテナ","その他","仮想パス","種類","拡張子","アセットを開く","プレビューするスタティックメッシュを選択","選択したメッシュをプレビュー","テクスチャをエクスポート...","パッケージレポートをエクスポート...","パッケージのエクスポートを調べるには .uasset または .umap ファイルを選択してください。","準備完了。ゲームディレクトリを選択してください。"],
        ["zh-CN"] = ["Unbinder","Unreal Engine 存档与资源包浏览器","浏览 Unreal 资源包、检查资源、预览纹理并探索静态网格，全部在 Windows 桌面上完成。","体验演示","TESTING BUILD","语言","游戏目录","选择 Unreal 游戏安装文件夹...","引擎版本","浏览...","扫描存档","资源库","尚未扫描目录","加密状态：尚未扫描。","纹理预览","选择所选资源包中的纹理","选择包含纹理的资源包以预览第一张纹理。","虚拟文件索引","搜索虚拟路径","所有文件类型","资源包","导出数据","批量数据","容器","其他","虚拟路径","类型","扩展名","打开资源","选择要预览的静态网格","预览所选网格","导出纹理...","导出资源包报告...","选择 .uasset 或 .umap 文件以检查其导出内容。","就绪。请选择游戏目录以开始。"]
    };

    public static string CurrentLanguage { get; private set; } = "en";

    public static void Initialize(ResourceDictionary resources)
    {
        _resources = resources;
        var preferred = "en";
        try { if (File.Exists(SettingsPath)) preferred = File.ReadAllText(SettingsPath).Trim(); } catch { }
        SetLanguage(Languages.Contains(preferred, StringComparer.Ordinal) ? preferred : "en", false);
    }

    public static void SetLanguage(string code, bool persist = true)
    {
        if (_resources is null) return;
        if (!Text.ContainsKey(code)) code = "en";
        var dictionary = new ResourceDictionary();
        var values = Text[code];
        for (var i = 0; i < Keys.Length; i++) dictionary[Keys[i]] = values[i];
        if (_active is not null) _resources.MergedDictionaries.Remove(_active);
        _resources.MergedDictionaries.Add(dictionary);
        _active = dictionary;
        CurrentLanguage = code;
        if (!persist) return;
        try { Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!); File.WriteAllText(SettingsPath, code); } catch { }
    }
}
