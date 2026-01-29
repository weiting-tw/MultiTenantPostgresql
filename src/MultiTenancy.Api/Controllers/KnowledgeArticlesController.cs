namespace MultiTenancy.Api.Controllers;

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MultiTenancy.Api.Data;
using MultiTenancy.Api.Entities;
using MultiTenancy.Core;

[ApiController]
[Route("api/articles")]
public class KnowledgeArticlesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantService _tenantService;

    public KnowledgeArticlesController(AppDbContext db, ITenantService tenantService)
    {
        _db = db;
        _tenantService = tenantService;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<KnowledgeArticle>>> GetAll(CancellationToken ct)
    {
        var tenant = _tenantService.GetCurrentTenant();
        if (tenant is null)
            return BadRequest("Tenant context not available. Provide X-Tenant-Id header.");

        var articles = await _db.KnowledgeArticles.ToListAsync(ct);
        return Ok(articles);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<KnowledgeArticle>> GetById(int id, CancellationToken ct)
    {
        var article = await _db.KnowledgeArticles.FindAsync([id], ct);
        return article is null ? NotFound() : Ok(article);
    }

    [HttpPost]
    public async Task<ActionResult<KnowledgeArticle>> Create(
        [FromBody] CreateArticleRequest request, CancellationToken ct)
    {
        var article = new KnowledgeArticle
        {
            Title = request.Title,
            Content = request.Content,
            Category = request.Category,
            CreatedBy = request.CreatedBy
        };

        _db.KnowledgeArticles.Add(article);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetById), new { id = article.Id }, article);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var article = await _db.KnowledgeArticles.FindAsync([id], ct);
        if (article is null) return NotFound();

        _db.KnowledgeArticles.Remove(article);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("tenant-info")]
    public ActionResult<object> GetTenantInfo()
    {
        var tenant = _tenantService.GetCurrentTenant();
        if (tenant is null)
            return BadRequest("No tenant context");

        return Ok(new
        {
            tenant.TenantId,
            tenant.TenantName,
            tenant.Tier,
            tenant.SchemaName,
            DbContextSchema = _db.CurrentSchema
        });
    }
}

public record CreateArticleRequest(string Title, string? Content, string? Category, string? CreatedBy);
