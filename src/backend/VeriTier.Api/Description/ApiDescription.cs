using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Scalar.AspNetCore;
using VeriTier.Api.Endpoints;
using VeriTier.Api.Hosting;
using VeriTier.Api.Security;
using VeriTier.Domain;

namespace VeriTier.Api.Description;

/// <summary>
/// The OpenAPI document and Scalar, only in Development (ADR-0023). The document is also in <c>docs/api/openapi.json</c>, and a test
/// compares both.
/// </summary>
internal static class ApiDescription
{
    public const string DocumentPath = "/openapi/v1.json";
    public const string ScalarPath = "/scalar";

    private const string After = "The `next` of the answer before, unchanged. Without it, from the start.";
    private const string HealthTag = "health";
    private const string ProblemSchema = "Problem";
    private const string Anonymous = "Who may call it: everyone, also without a token.";

    private const string RetryAfter = "Retry-After";

    // What the pipeline answers. These problems have no code.
    private static readonly Dictionary<int, string> _withoutCode = new()
    {
        [StatusCodes.Status401Unauthorized] = "No valid token.",
        [StatusCodes.Status403Forbidden] = "The token has no permission for this.",
        [StatusCodes.Status413PayloadTooLarge] = "The body has more than 64 KiB.",
        [StatusCodes.Status415UnsupportedMediaType] = "The body is not JSON.",
        [StatusCodes.Status429TooManyRequests] = "Too many requests in this minute.",
        [StatusCodes.Status500InternalServerError] = "A fault of the api.",
    };

    public static void AddApiDescription(this IHostApplicationBuilder builder)
    {
        if (!builder.Environment.IsDevelopment())
        {
            return;
        }

        builder.Services.AddOpenApi("v1", options =>
        {
            options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
            options.AddSchemaTransformer((schema, _, _) =>
            {
                // The api also reads a number in quotes. The document says what it writes.
                if (schema.Type is { } type && (type & (JsonSchemaType.Integer | JsonSchemaType.Number)) != 0)
                {
                    schema.Type = type & ~JsonSchemaType.String;
                    schema.Pattern = null;
                }

                return Task.CompletedTask;
            });
            options.AddOperationTransformer((operation, context, _) =>
            {
                Describe(operation, context);
                return Task.CompletedTask;
            });
            options.AddDocumentTransformer((document, _, _) =>
            {
                Complete(document);
                return Task.CompletedTask;
            });
        });
    }

    public static void MapApiDescription(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            return;
        }

        app.MapOpenApi().AllowAnonymous();
        app.MapScalarApiReference(ScalarPath, options => options
            .WithTitle("VeriTier API")
            .AddPreferredSecuritySchemes([JwtBearerDefaults.AuthenticationScheme])
            // Each of these can send something to a host of Scalar, the tools with "Share" and "Deploy". A token is not kept after a
            // reload, which is the default.
            .DisableTelemetry().DisableAgent().DisableMcp().HideDeveloperTools().HideClientButton()).AllowAnonymous();
    }

    /// <summary>Who may call an endpoint with this policy. A test asks the policies themselves.</summary>
    internal static string WordsFor(string policy) => policy switch
    {
        Policies.SignedIn => "everyone who is signed in.",
        Policies.PrepareCustomerFiles or Policies.WorkCases or Policies.DecideFiles or Policies.StartReviews or Policies.CloseFiles =>
            "an Analyst or a Reviewer.",
        Policies.PublishScreeningLists or Policies.RunRetention or Policies.ReadAudit => "an Admin.",
        _ => throw new InvalidOperationException($"No words for the policy {policy}."),
    };

    private static void Describe(OpenApiOperation operation, OpenApiOperationTransformerContext context)
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        var document = context.Document!;
        var path = "/" + context.Description.RelativePath;
        var policy = metadata.OfType<IAllowAnonymous>().Any()
            ? null
            : metadata.OfType<IAuthorizeData>().Select(data => data.Policy).OfType<string>().Single();
        // The third part of /api/v1/customer-files/{id}.
        operation.Tags = new HashSet<OpenApiTagReference> { new(path.Split('/')[3], document) };
        operation.Description = policy is null ? Anonymous : $"Who may call it: {WordsFor(policy)}";
        if (policy is not null)
        {
            operation.Security = [new() { [new OpenApiSecuritySchemeReference(JwtBearerDefaults.AuthenticationScheme, document)] = [] }];
        }

        var criteria = metadata.OfType<EndpointCriteria>().SingleOrDefault()?.Type.Name ?? string.Empty;
        foreach (var parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
        {
            if (parameter.Name == "after")
            {
                parameter.Description = After;
                parameter.Schema = new OpenApiSchema { Type = JsonSchemaType.String };
            }
            else if (parameter.Name is { } name && ClosedLists.Find(criteria, name) is { } list)
            {
                parameter.Schema = Reference(document, list);
            }
        }

        var failures = metadata.OfType<EndpointFailures>().SelectMany(item => item.Failures).Select(Problems.From)
            .ToLookup(problem => problem.StatusCode, problem => problem.ProblemDetails);
        var statuses = new SortedSet<int>(failures.Select(group => group.Key))
        {
            StatusCodes.Status429TooManyRequests, StatusCodes.Status500InternalServerError,
        };
        if (!metadata.OfType<NeedsNoDatabase>().Any())
        {
            statuses.Add(StatusCodes.Status503ServiceUnavailable);
        }

        if (policy is not null)
        {
            statuses.UnionWith([StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden]);
        }

        var hasBody = metadata.OfType<IAcceptsMetadata>().Any();
        // Only a value that is not text can be unreadable: a list of the api checks its texts itself.
        var isUnreadable = hasBody || context.Description.ParameterDescriptions.Any(
            parameter => parameter.Source.Id == "Query" && parameter.Type != typeof(string));
        if (isUnreadable)
        {
            statuses.Add(StatusCodes.Status400BadRequest);
        }

        if (hasBody)
        {
            statuses.UnionWith([StatusCodes.Status413PayloadTooLarge, StatusCodes.Status415UnsupportedMediaType]);
        }

        operation.Responses ??= [];
        if (operation.Responses.TryGetValue("201", out var created))
        {
            ((OpenApiResponse)created).Headers = Header("Location", "The address of what was created.", JsonSchemaType.String);
        }

        foreach (var status in statuses)
        {
            var codes = failures[status].Select(problem => (Code: (string)problem.Extensions["code"]!, problem.Title)).ToList();
            if (status == StatusCodes.Status400BadRequest && isUnreadable)
            {
                codes.Add(("malformed_request", "The body or a parameter cannot be read."));
            }

            operation.Responses[$"{status}"] = codes.Count == 0
                ? new OpenApiResponseReference($"{(HttpStatusCode)status}", document)
                : new OpenApiResponse
                {
                    // The pipeline also answers 403, and then without a code.
                    Description = (status == StatusCodes.Status403Forbidden ? _withoutCode[status] + "\n" : string.Empty)
                        + string.Join('\n', codes.Select(item => $"- `{item.Code}`: {item.Title}")),
                    Content = ProblemContent(Problem(document, status, codes.Select(item => item.Code), failures[status])),
                };
        }
    }

    private static Dictionary<string, OpenApiMediaType> ProblemContent(IOpenApiSchema schema) => new()
    {
        ["application/problem+json"] = new() { Schema = schema },
    };

    private static OpenApiSchema Problem(OpenApiDocument document, int status, IEnumerable<string> codes, IEnumerable<ProblemDetails> problems)
    {
        var keys = problems.SelectMany(problem => problem.Extensions.Keys).ToHashSet();
        var properties = new Dictionary<string, IOpenApiSchema>
        {
            ["code"] = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [.. codes.Select(code => (JsonNode)code)] },
        };
        if (keys.Contains("errors"))
        {
            properties["errors"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Array,
                Description = "With `invalid_fields`: what is wrong with each field.",
                Items = new OpenApiSchemaReference(nameof(FieldError), document),
            };
        }

        if (keys.Contains("existingId"))
        {
            properties["existingId"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Format = "uuid",
                Description = "What is there already.",
            };
        }

        return new OpenApiSchema
        {
            AllOf = [new OpenApiSchemaReference(ProblemSchema, document)],
            Properties = properties,
            Required = status == StatusCodes.Status403Forbidden ? null : new HashSet<string> { "code" },
        };
    }

    private static void Complete(OpenApiDocument document)
    {
        document.Info = new OpenApiInfo
        {
            Title = "VeriTier API",
            Version = "v1",
            Description = """
                Onboarding of invented customers: files, screening, risk, cases, decisions, reviews, retention and the audit trail.

                Errors are problem details. `code` is stable and `title` is not. A list has pages of 50: send `next` as `after`, unchanged.

                No field of a request body is marked as required here. The api names all the missing ones in one answer: `invalid_fields`, with
                the code `required` for each.
                """,
        };
        // It would be the address of whoever wrote the file. Without one, it is where the document comes from.
        document.Servers = null;
        document.Tags = document.Paths.Values.SelectMany(path => path.Operations!.Values).SelectMany(operation => operation.Tags!)
            .Select(tag => new OpenApiTag { Name = tag.Reference.Id }).Append(new OpenApiTag { Name = HealthTag })
            .DistinctBy(tag => tag.Name).ToHashSet();

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
        {
            [JwtBearerDefaults.AuthenticationScheme] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
            },
        };

        var schemas = document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        foreach (var (type, schema) in schemas.ToList())
        {
            foreach (var (name, property) in schema.Properties?.ToList() ?? [])
            {
                schema.Properties![name] = Property(document, type, name, property);
            }

            // An answer has every field, also the ones that a class computes. For a request the use case decides, see above.
            if (schema is OpenApiSchema { Properties: { } properties } described)
            {
                var isRequest = type.EndsWith("Input", StringComparison.Ordinal) || type.EndsWith("Edit", StringComparison.Ordinal)
                    || type.EndsWith("Request", StringComparison.Ordinal);
                described.Required = isRequest ? null : properties.Keys.ToHashSet();
            }
        }

        foreach (var list in ClosedLists.All)
        {
            schemas[list.Name] = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [.. list.Values.Select(value => (JsonNode)value)] };
        }

        schemas[nameof(FieldError)] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Required = new HashSet<string> { "field", "code" },
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["field"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Its name in the request." },
                ["code"] = Reference(document, ClosedLists.FieldErrors),
            },
        };
        schemas[ProblemSchema] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Required = new HashSet<string> { "title", "status", "traceId" },
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["type"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "What the status means. A 429 has none." },
                ["title"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["status"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" },
                ["traceId"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "To find the request in the logs." },
            },
        };
        document.Components.Responses = _withoutCode.ToDictionary(
            item => $"{(HttpStatusCode)item.Key}",
            item => (IOpenApiResponse)new OpenApiResponse
            {
                Description = item.Value,
                Headers = item.Key == StatusCodes.Status429TooManyRequests
                    ? Header(RetryAfter, "Seconds.", JsonSchemaType.Integer)
                    : null,
                Content = ProblemContent(new OpenApiSchemaReference(ProblemSchema, document)),
            });
        const int unavailable = StatusCodes.Status503ServiceUnavailable;
        document.Components.Responses[$"{(HttpStatusCode)unavailable}"] = new OpenApiResponse
        {
            Description = $"- `{ErrorHandling.Unavailable}`: The database cannot be reached now. Whether a write was saved is not known.",
            Headers = Header(RetryAfter, "Seconds.", JsonSchemaType.Integer),
            Content = ProblemContent(Problem(document, unavailable, [ErrorHandling.Unavailable], [])),
        };
        document.Components.Schemas = new SortedDictionary<string, IOpenApiSchema>(schemas, StringComparer.Ordinal);

        // Health checks are not in the description that ASP.NET Core makes of its endpoints.
        document.Paths[HealthEndpoints.HealthPath] = Health(document, "Says whether the api and its database work.", canFail: true);
        document.Paths[HealthEndpoints.AlivePath] = Health(document, "Says whether the process answers.", canFail: false);
    }

    private static OpenApiPathItem Health(OpenApiDocument document, string summary, bool canFail)
    {
        var responses = new OpenApiResponses { ["200"] = Word("It does.", "Healthy") };
        if (canFail)
        {
            responses["503"] = Word("It does not.", "Unhealthy");
        }

        return new OpenApiPathItem
        {
            Operations = new Dictionary<HttpMethod, OpenApiOperation>
            {
                [HttpMethod.Get] = new()
                {
                    Tags = new HashSet<OpenApiTagReference> { new(HealthTag, document) },
                    Summary = summary,
                    Description = Anonymous,
                    Responses = responses,
                },
            },
        };

        static OpenApiResponse Word(string description, string word) => new()
        {
            Description = description,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["text/plain"] = new() { Schema = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [word] } },
            },
        };
    }

    /// <summary>Says what the type of the property does not: its closed list, a date in a text, or that a cursor is not to be read.</summary>
    private static IOpenApiSchema Property(OpenApiDocument document, string type, string name, IOpenApiSchema property)
    {
        if (property is not OpenApiSchema schema)
        {
            return property;
        }

        if (name is "after" or "next")
        {
            schema.Format = schema.Type?.HasFlag(JsonSchemaType.String) == true ? null : schema.Format;
            schema.Description = name == "next"
                ? "Send it as `after`, unchanged, to go on. Null at the end."
                : After;
        }
        else if (name == "dateOfBirth")
        {
            schema.Format = "date";
        }
        else if (ClosedLists.Find(type, name) is { } list)
        {
            if (schema.Type?.HasFlag(JsonSchemaType.Array) == true)
            {
                schema.Items = Reference(document, list);
            }
            else if (schema.Type?.HasFlag(JsonSchemaType.String) == true)
            {
                return schema.Type.Value.HasFlag(JsonSchemaType.Null)
                    ? new OpenApiSchema { OneOf = [new OpenApiSchema { Type = JsonSchemaType.Null }, Reference(document, list)] }
                    : Reference(document, list);
            }
        }

        return schema;
    }

    private static OpenApiSchemaReference Reference(OpenApiDocument document, ClosedValues list) => new(list.Name, document);

    private static Dictionary<string, IOpenApiHeader> Header(string name, string description, JsonSchemaType type) => new()
    {
        [name] = new OpenApiHeader { Description = description, Schema = new OpenApiSchema { Type = type } },
    };
}
