using Microsoft.AspNetCore.Mvc;
using Moq;
using Nop.Core;
using Nop.Core.Domain.Catalog;
using Nop.Core.Domain.Common;
using Nop.Core.Domain.Customers;
using Nop.Core.Domain.Directory;
using Nop.Core.Domain.Localization;
using Nop.Core.Domain.Media;
using Nop.Core.Domain.Tax;
using Nop.Core.Domain.Vendors;
using Nop.Services.Catalog;
using Nop.Services.Media;
using Nop.Web.Areas.Admin.Controllers;
using Nop.Web.Areas.Admin.Models.Catalog;
using NUnit.Framework;

namespace Nop.Tests.Nop.Web.Tests.Admin.Controllers;

[TestFixture]
public class ProductController3dObjectTests
{
    private Mock<IPictureService> _pictureService;
    private Mock<IProductService> _productService;
    private Mock<IWorkContext> _workContext;

    private readonly Vendor _vendor = new() { Id = 10 };
    private readonly Product _ownProduct = new() { Id = 100, VendorId = 10, Name = "Own" };

    [SetUp]
    public void SetUp()
    {
        _pictureService = new Mock<IPictureService>();
        _productService = new Mock<IProductService>();
        _workContext = new Mock<IWorkContext>();

        _workContext.Setup(s => s.GetCurrentVendorAsync()).ReturnsAsync(_vendor);
        _productService.Setup(s => s.GetProductByIdAsync(_ownProduct.Id)).ReturnsAsync(_ownProduct);
        _productService.Setup(s => s.UpdateProduct3dObjectAsync(It.IsAny<Product3dObject>())).Returns(Task.CompletedTask);
        _productService.Setup(s => s.DeleteProduct3dObjectAsync(It.IsAny<Product3dObject>())).Returns(Task.CompletedTask);
        _pictureService.Setup(s => s.DeletePictureAsync(It.IsAny<Picture>())).Returns(Task.CompletedTask);
    }

    [Test]
    public async Task SaveKeepsTheObjectOnTheAuthorizedProduct()
    {
        var ownObject = new Product3dObject
        {
            Id = 5,
            ProductId = _ownProduct.Id,
            FileName = "own_00100.glb",
            AltAttribute = "Own model"
        };
        _productService.Setup(s => s.GetProduct3dObjectAsync(_ownProduct)).ReturnsAsync(ownObject);

        var result = await CreateController().Product3dObjectSave(_ownProduct.Id, new Product3dObjectModel
        {
            Id = 50,
            AltAttribute = "Stolen",
            PreviewPictureId = 9
        });

        Assert.That(Error(result), Is.Not.Null);
        _productService.Verify(s => s.UpdateProduct3dObjectAsync(It.IsAny<Product3dObject>()), Times.Never);
        _pictureService.Verify(s => s.DeletePictureAsync(It.IsAny<Picture>()), Times.Never);
        Assert.That(ownObject.ProductId, Is.EqualTo(_ownProduct.Id));
        Assert.That(ownObject.FileName, Is.EqualTo("own_00100.glb"));
        Assert.That(ownObject.AltAttribute, Is.EqualTo("Own model"));
    }

    [Test]
    public async Task SaveRejectsAPictureThatIsStillInUse()
    {
        var ownObject = new Product3dObject
        {
            Id = 5,
            ProductId = _ownProduct.Id,
            FileName = "own_00100.glb",
            PreviewPictureId = 3
        };
        var sharedPicture = new Picture { Id = 9 };
        _productService.Setup(s => s.GetProduct3dObjectAsync(_ownProduct)).ReturnsAsync(ownObject);
        _pictureService.Setup(s => s.GetPictureByIdAsync(sharedPicture.Id)).ReturnsAsync(sharedPicture);
        _pictureService.Setup(s => s.IsPictureReferencedAsync(sharedPicture.Id, ownObject.Id)).ReturnsAsync(true);

        var result = await CreateController().Product3dObjectSave(_ownProduct.Id, new Product3dObjectModel
        {
            Id = ownObject.Id,
            PreviewPictureId = sharedPicture.Id
        });

        Assert.That(Error(result), Is.Not.Null);
        _productService.Verify(s => s.UpdateProduct3dObjectAsync(It.IsAny<Product3dObject>()), Times.Never);
        _pictureService.Verify(s => s.DeletePictureAsync(It.IsAny<Picture>()), Times.Never);
        Assert.That(ownObject.PreviewPictureId, Is.EqualTo(3));
    }

    [Test]
    public async Task SaveReplacesAnUnusedPreview()
    {
        var ownObject = new Product3dObject
        {
            Id = 5,
            ProductId = _ownProduct.Id,
            FileName = "own_00100.glb",
            PreviewPictureId = 3,
            AltAttribute = "Before"
        };
        var oldPicture = new Picture { Id = 3 };
        var newPicture = new Picture { Id = 8 };
        _productService.Setup(s => s.GetProduct3dObjectAsync(_ownProduct)).ReturnsAsync(ownObject);
        _pictureService.Setup(s => s.GetPictureByIdAsync(oldPicture.Id)).ReturnsAsync(oldPicture);
        _pictureService.Setup(s => s.GetPictureByIdAsync(newPicture.Id)).ReturnsAsync(newPicture);
        _pictureService.Setup(s => s.IsPictureReferencedAsync(It.IsAny<int>(), ownObject.Id)).ReturnsAsync(false);

        var result = await CreateController().Product3dObjectSave(_ownProduct.Id, new Product3dObjectModel
        {
            Id = ownObject.Id,
            PreviewPictureId = newPicture.Id,
            AltAttribute = "After"
        });

        Assert.That(Succeeded(result), Is.True);
        _pictureService.Verify(s => s.DeletePictureAsync(oldPicture), Times.Once);
        _productService.Verify(s => s.UpdateProduct3dObjectAsync(
            It.Is<Product3dObject>(saved =>
                saved.Id == ownObject.Id &&
                saved.ProductId == _ownProduct.Id &&
                saved.FileName == "own_00100.glb" &&
                saved.PreviewPictureId == newPicture.Id &&
                saved.AltAttribute == "After")), Times.Once);
    }

    [Test]
    public async Task DeleteLeavesAPictureThatIsStillInUse()
    {
        var ownObject = new Product3dObject
        {
            Id = 5,
            ProductId = _ownProduct.Id,
            PreviewPictureId = 9
        };
        _productService.Setup(s => s.GetProduct3dObjectAsync(_ownProduct)).ReturnsAsync(ownObject);
        _pictureService.Setup(s => s.IsPictureReferencedAsync(9, ownObject.Id)).ReturnsAsync(true);

        var result = await CreateController().Product3dObjectSave(_ownProduct.Id, new Product3dObjectModel { Id = 0 });

        Assert.That(Succeeded(result), Is.True);
        _pictureService.Verify(s => s.DeletePictureAsync(It.IsAny<Picture>()), Times.Never);
        _productService.Verify(s => s.DeleteProduct3dObjectAsync(ownObject), Times.Once);
    }

    private static string Error(IActionResult result)
    {
        var json = result as JsonResult;
        return json?.Value?.GetType().GetProperty("error")?.GetValue(json.Value)?.ToString();
    }

    private static bool Succeeded(IActionResult result)
    {
        var json = result as JsonResult;
        return json?.Value?.GetType().GetProperty("success")?.GetValue(json.Value) is true;
    }

    private ProductController CreateController()
    {
        return new ProductController(
            new AdminAreaSettings(),
            new CustomerSettings(),
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            null,
            null, null, null,
            null,
            null, null, null, null,
            _pictureService.Object,
            null, null, null, null, null,
            _productService.Object,
            null, null, null, null, null, null, null, null, null, null, null,
            _workContext.Object,
            new CurrencySettings(),
            new LocalizationSettings(),
            new MediaSettings(),
            new TaxSettings(),
            new VendorSettings());
    }
}
