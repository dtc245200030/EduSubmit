using Microsoft.EntityFrameworkCore;
using Shared.Entities;

namespace Worker.Data;

public class WorkerDbContext : DbContext
{
    public WorkerDbContext(DbContextOptions<WorkerDbContext> options) : base(options) { }

    public DbSet<Submission> Submissions => Set<Submission>();
}
