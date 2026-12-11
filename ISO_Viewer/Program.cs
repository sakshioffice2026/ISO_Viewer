using ISO_Viewer.Business.Contracts;
using ISO_Viewer.Business.GA;
using ISO_Viewer.Business.Services;
using ISO_Viewer.Database.Context;
using ISO_Viewer.Repository.Contracts;
using ISO_Viewer.Repository.Repositories;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")!;
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseMySql(connectionString, ServerVersion.AutoDetect(connectionString)));

// Repositories
builder.Services.AddScoped<ILineGroupRepository, LineGroupRepository>();
builder.Services.AddScoped<IDrawingRepository, DrawingRepository>();
builder.Services.AddScoped<IPipeLineSpecRepository, PipeLineSpecRepository>();
builder.Services.AddScoped<IGroupOverrideRepository, GroupOverrideRepository>();
builder.Services.AddScoped<ILineGroupDrawingRepository, LineGroupDrawingRepository>();

// Services
builder.Services.AddScoped<ILookupService, LookupService>();
builder.Services.AddScoped<IDrawingService, DrawingService>();
builder.Services.AddScoped<IExcelReader, ExcelImportService>();
builder.Services.AddScoped<IModelReader, GlbModelReader>();
builder.Services.AddSingleton<IGaService, GaService>();
var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".glb"] = "model/gltf-binary";
contentTypes.Mappings[".fbx"] = "application/octet-stream";
contentTypes.Mappings[".dxf"] = "application/dxf";
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypes });

app.UseRouting();

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Viewer}/{action=Index}/{id?}");

app.Run();