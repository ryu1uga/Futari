var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

// El relay solo guarda blobs cifrados de forma temporal; nunca ve contenido en claro.
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// TODO: POST   /blobs            (ella sube un blob cifrado)
// TODO: GET    /blobs/pending    (la PC consulta pendientes)
// TODO: GET    /blobs/{id}       (la PC descarga)
// TODO: DELETE /blobs/{id}       (la PC confirma y el relay lo borra)

app.Run();
