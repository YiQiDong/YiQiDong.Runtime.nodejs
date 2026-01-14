using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Quick.Build;
using SharpCompress.Archives;
using YiQiDong.Core;

var appFolder = QbFolder.GetAppFolder();
if (appFolder == Environment.CurrentDirectory)
    Environment.CurrentDirectory = Path.GetFullPath("../../../../../");

//准备目录变量
var baseFolder = Environment.CurrentDirectory;

if (!Directory.Exists("bin"))
    Directory.CreateDirectory("bin");

var Id = "nodejs";
var Version = "24.13.0";
var extractionOptions = new SharpCompress.Common.ExtractionOptions()
{
    ExtractFullPath = true,
    Overwrite = true,
    PreserveFileTime = true
};

var displayDownloadProgress = new Action<QbNet.TransferProgress>(t =>
{
    QbConsole.DisplaySameLineInConsole($"[{t.Current * 100 / t.Total}%]进度：{t.Current.ToString("N0")}/{t.Total.ToString("N0")}，速度：{t.Speed.ToString("N0")}，剩余时间：{t.RemainingTime}");
});

HttpClient client = new HttpClient();
var archDict = new Dictionary<string, string>()
{
    ["win-x64"] = "win-x64",
    ["win-x86"] = "win-x86",
    ["linux-x64"] = "linux-x64",
    ["linux-arm"] = "linux-armv7l",
    ["linux-arm64"] = "linux-arm64",
    ["osx-x64"] = "darwin-x64",
    ["osx-arm64"] = "darwin-arm64"
};
Console.WriteLine("请选择打包架构(一个都不勾选代表全选)：");
var selectArchs = QbSelect.MultiSelect(archDict.ToArray(), selectedForegroundColor: ConsoleColor.Green);
if (selectArchs == null || selectArchs.Length == 0)
    selectArchs = archDict.Keys.ToArray();

Dictionary<string, string> mirrorDict = new Dictionary<string, string>()
{
    ["https://nodejs.org/download/release/"] = "nodejs.org",
    ["https://npmmirror.com/mirrors/node/"] = "npmmirror.com"
};

Console.WriteLine($"请选择下载镜像站：");
var mirror = QbSelect.ArrowSelect(mirrorDict.ToDictionary(t => t.Key, t => t.Value).ToArray(), selectedForegroundColor: ConsoleColor.Green);

foreach (var arch in selectArchs)
{
    Console.WriteLine($"正在打包[{arch}]...");
    
    var url = $"{mirror}v{Version}/node-v{Version}-{archDict[arch]}";
    if (arch.StartsWith("win"))
        url += ".7z";
    else
        url += ".tar.gz";
    var tmpFileName = Path.Combine("bin", Path.GetFileName(url));
    var tmpFolder = Path.Combine("bin", $"{Id}-{Version}-{arch}");
    if (Directory.Exists(tmpFolder))
        Directory.Delete(tmpFolder, true);
    Directory.CreateDirectory(tmpFolder);
    var fileExt = Path.GetExtension(url);
    try
    {
        if (!File.Exists(tmpFileName))
        {
            Console.WriteLine($"正在从[{url}]下载...");
            QbNet.DownloadFile(url, tmpFileName, CancellationToken.None, displayDownloadProgress).Wait();
        }
        Console.WriteLine($"文件[{tmpFileName}]下载完成，正在解压...");
        switch (fileExt)
        {
            case ".7z":
                {
                    using (var archive = SharpCompress.Archives.SevenZip.SevenZipArchive.Open(tmpFileName))
                        archive.WriteToDirectory(tmpFolder, extractionOptions);
                    break;
                }
            default:
                {
                    var tarFile = Path.GetFileNameWithoutExtension(tmpFileName);
                    if (File.Exists(tarFile))
                        File.Delete(tarFile);
                    using (var archive = SharpCompress.Archives.GZip.GZipArchive.Open(tmpFileName))
                    using (var gzStream = archive.Entries.First().OpenEntryStream())
                    using (var tarFs = new FileStream(tarFile, FileMode.Create))
                        gzStream.CopyTo(tarFs);

                    using (var archive = SharpCompress.Archives.Tar.TarArchive.Open(tarFile))
                        archive.WriteToDirectory(tmpFolder, extractionOptions);
                    File.Delete(tarFile);
                    break;
                }
        }
        var extraFolder = Directory.GetDirectories(tmpFolder).First();
        foreach (var item in Directory.GetDirectories(extraFolder))
            Directory.Move(item, Path.Combine(tmpFolder, Path.GetFileName(item)));
        foreach (var item in Directory.GetFiles(extraFolder))
            File.Move(item, Path.Combine(tmpFolder, Path.GetFileName(item)));
        Directory.Delete(extraFolder);
        Console.WriteLine($"正在打包易启动运行库文件...");
        //生成元信息文件
        var metaObj = new YiQiDong.Core.Protocol.V1.Model.RuntimeInfo()
        {
            Id = $"{Id}-{Version}",
            Name = Id,
            Version = Version,
            BuildTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Description = "Node.js 是一个开源的、跨平台的 JavaScript 运行时环境。",
            Platform = new[] { arch },
            Path = new[] { "$RUNTIME_DIR/bin" },
            ExecuteFiles = new[] { "$RUNTIME_DIR/bin/node" },
            TestCommand = new Dictionary<string, string[]>()
            {
                ["版本"] = new[] { "node", "--version" }
            }
        };
        if (arch.StartsWith("win-"))
        {
            metaObj.Path = new[] { "$RUNTIME_DIR" };
            metaObj.ExecuteFiles = new[] { "$RUNTIME_DIR/node.exe" };
        }
        var metaFile = Path.Combine(tmpFolder, Consts.RUNTIME_META_FILE);
        File.WriteAllText(metaFile, JsonSerializer.Serialize(metaObj, new JsonSerializerOptions()
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = true
        }), Encoding.UTF8);
        //打包
        using (var archive2 = SharpCompress.Archives.Zip.ZipArchive.Create())
        {
            archive2.AddAllFromDirectory(tmpFolder);
            archive2.SaveTo($"bin/{Id}-{Version}-{arch}_{DateTime.Now.ToString("yyyyMMddHHmmss")}.yrt",
                new SharpCompress.Writers.WriterOptions(SharpCompress.Common.CompressionType.LZMA));
        }
    }
    catch
    {
        throw;
    }
    finally
    {
        if (Directory.Exists(tmpFolder))
            Directory.Delete(tmpFolder, true);
        if (File.Exists(tmpFileName))
            File.Delete(tmpFileName);
    }
}

//打开窗口
QbGui.OpenFolder("bin");
