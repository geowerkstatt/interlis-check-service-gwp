using Geowerkstatt.Ilicop.Web.Exceptions;
using Geowerkstatt.Ilicop.Web.Ilitools;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Geowerkstatt.Ilicop.Web;

[TestClass]
public class GwpProcessorTest
{
    private GwpProcessor processor;
    private DirectoryInfo homeDirectory;

    [TestInitialize]
    public void Initialize()
    {
        var optionsMock = new Mock<IOptions<GwpProcessorOptions>>();
        var fileProviderMock = new Mock<IFileProvider>();
        homeDirectory = Directory.CreateTempSubdirectory("GwpProcessorTest");
        fileProviderMock.SetupGet(x => x.HomeDirectory).Returns(homeDirectory);
        var loggerMock = new Mock<ILogger<GwpProcessor>>();

        var ilitoolsExecutor = new IlitoolsExecutor(new Mock<ILogger<IlitoolsExecutor>>().Object, new IlitoolsEnvironment(), new Mock<IConfiguration>().Object);

        optionsMock.SetupGet(x => x.Value).Returns(new GwpProcessorOptions
        {
            ConfigDir = "config",
            AdditionalFilesFolderName = "AdditionalFiles",
            DataGpkgFileName = "data.gpkg",
            ZipFileName = "result.zip",
        });

        processor = new GwpProcessor(optionsMock.Object, fileProviderMock.Object, ilitoolsExecutor, loggerMock.Object);
    }

    [TestCleanup]
    public void Cleanup() => homeDirectory.Delete(true);

    [TestMethod]
    [DataRow(
        new string[] { "ModelA.Topic1", "ModelB.Topic2", "ModelC.Topic3" },
        new string[] { "ModelA", "ModelB" },
        new string[] { "ModelC" })
    ]
    [DataRow(
        new string[] { "ModelA.Topic1", "ModelB.Topic2" },
        new string[] { "ModelA", "ModelB" },
        new string[] { })
    ]
    [DataRow(
        new string[] { "ModelA.Topic1", "ModelB.Topic2", "ModelZ.Topic3" },
        new string[] { "ModelA{ ModelB ModelC ModelD}", "ModelE" },
        new string[] { "ModelZ" })
    ]
    [DataRow(
        new string[] { "ModelA.Topic1", "ModelB.Topic2", "ModelE.Topic3", "ModelF.Topic4", "ModelG.Topic5", "ModelI.Topic6" },
        new string[] { "ModelA{ ModelB ModelC ModelD} ModelE ModelF{ ModelG ModelH}", "ModelI" },
        new string[] { })
    ]
    public void GetBasketTopicsNotInModels(IEnumerable<string> topics, IEnumerable<string> models, IEnumerable<string> expectedResult)
    {
        var actualResult = processor.GetBasketTopicsNotInModels(topics, models).ToList();

        CollectionAssert.AreEqual(expectedResult.ToList(), actualResult);
    }

    [TestMethod]
    public void UnzipTransferFileImportsCataloguesFirstAndHidesThemFromValidator()
    {
        var zip = CreateZip("data_a.xtf", "catalogue.XML", "data_b.xtf", "organisations.xml");

        var extractedFiles = processor.UnzipTransferFile(zip);

        CollectionAssert.AreEqual(
            new[] { "catalogue.XML", "organisations.xml", "data_a.xtf", "data_b.xtf" },
            extractedFiles.Select(f => f.DisplayName).ToList());
        Assert.IsTrue(extractedFiles.All(f => File.Exists(f.FilePath) && Path.GetExtension(f.FilePath) == ".xtf"));
        Assert.AreEqual(0, homeDirectory.GetFiles("*.xml").Length);
    }

    [TestMethod]
    public void UnzipTransferFileRejectsUnsupportedFileTypes()
    {
        var zip = CreateZip("data.xtf", "data.gpkg");

        Assert.ThrowsExactly<UnknownExtensionException>(() => processor.UnzipTransferFile(zip));
    }

    private NamedFile CreateZip(params string[] entryNames)
    {
        var zipPath = Path.Combine(homeDirectory.FullName, "upload.zip");
        using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            foreach (var entryName in entryNames)
            {
                using var writer = new StreamWriter(archive.CreateEntry(entryName).Open());
                writer.Write("<TRANSFER/>");
            }
        }

        return new NamedFile(zipPath);
    }
}
