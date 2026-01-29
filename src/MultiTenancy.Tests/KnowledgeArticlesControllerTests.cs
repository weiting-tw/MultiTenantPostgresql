namespace MultiTenancy.Tests;

using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MultiTenancy.Api.Controllers;
using MultiTenancy.Api.Data;
using MultiTenancy.Api.Entities;
using MultiTenancy.Core;
using NSubstitute;
using Xunit;

public class KnowledgeArticlesControllerTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly ITenantService _tenantService;
    private readonly KnowledgeArticlesController _controller;

    public KnowledgeArticlesControllerTests()
    {
        var tenant = new TenantInfo
        {
            TenantId = "test_t1", TenantName = "Test", Tier = TenantTier.Free,
            Host = "localhost", DatabaseName = "db", SchemaName = "test_schema"
        };

        _tenantService = Substitute.For<ITenantService>();
        _tenantService.GetCurrentTenant().Returns(tenant);

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"test_{Guid.NewGuid()}")
            .Options;

        _db = new AppDbContext(options, _tenantService);
        _db.Database.EnsureCreated();
        _controller = new KnowledgeArticlesController(_db, _tenantService);
    }

    public void Dispose()
    {
        _db.Database.EnsureDeleted();
        _db.Dispose();
    }

    [Fact]
    public async Task GetAll_Returns_Empty_When_No_Articles()
    {
        var result = await _controller.GetAll(CancellationToken.None);
        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var articles = ok.Value.Should().BeAssignableTo<IEnumerable<KnowledgeArticle>>().Subject;
        articles.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAll_Returns_BadRequest_When_No_Tenant()
    {
        _tenantService.GetCurrentTenant().Returns((TenantInfo?)null);

        var result = await _controller.GetAll(CancellationToken.None);
        result.Result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Create_And_GetById_Roundtrip()
    {
        var request = new CreateArticleRequest("Test Title", "Content", "Cat", "user1");
        var createResult = await _controller.Create(request, CancellationToken.None);
        var created = createResult.Result.Should().BeOfType<CreatedAtActionResult>().Subject;
        var article = created.Value.Should().BeOfType<KnowledgeArticle>().Subject;
        article.Title.Should().Be("Test Title");

        var getResult = await _controller.GetById(article.Id, CancellationToken.None);
        var ok = getResult.Result.Should().BeOfType<OkObjectResult>().Subject;
        var fetched = ok.Value.Should().BeOfType<KnowledgeArticle>().Subject;
        fetched.Id.Should().Be(article.Id);
    }

    [Fact]
    public async Task GetById_Returns_NotFound_For_Missing_Id()
    {
        var result = await _controller.GetById(999, CancellationToken.None);
        result.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task Delete_Removes_Article()
    {
        var request = new CreateArticleRequest("ToDelete", null, null, null);
        var createResult = await _controller.Create(request, CancellationToken.None);
        var created = (createResult.Result as CreatedAtActionResult)!;
        var article = (created.Value as KnowledgeArticle)!;

        var deleteResult = await _controller.Delete(article.Id, CancellationToken.None);
        deleteResult.Should().BeOfType<NoContentResult>();

        var getResult = await _controller.GetById(article.Id, CancellationToken.None);
        getResult.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task Delete_Returns_NotFound_For_Missing_Id()
    {
        var result = await _controller.Delete(999, CancellationToken.None);
        result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public void GetTenantInfo_Returns_Tenant_Details()
    {
        var result = _controller.GetTenantInfo();
        result.Result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public void GetTenantInfo_Returns_BadRequest_When_No_Tenant()
    {
        _tenantService.GetCurrentTenant().Returns((TenantInfo?)null);
        var result = _controller.GetTenantInfo();
        result.Result.Should().BeOfType<BadRequestObjectResult>();
    }
}
