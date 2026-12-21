using System.Net;
using System.Text;
using KasseAPI_Final.Services.FinanzOnlineIntegration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KasseAPI_Final.Tests;

public sealed class SoapFinanzOnlineTransmissionQueryTransportTests
{
    [Fact]
    public async Task QueryAsync_InvalidContext_DoesNotCallHttp()
    {
        var handler = new StubHandler();
        var sut = Create(handler, endpoint: "https://fon.example/rkdb");

        var result = await sut.QueryAsync(ValidRequest(transmissionId: ""), Mapped(), "session-1");

        Assert.False(result.Success);
        Assert.Equal("RKDB_QUERY_CONTEXT_INVALID", result.ErrorCode);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task QueryAsync_MissingEndpoint_ReturnsNotConfigured()
    {
        var handler = new StubHandler();
        var sut = Create(handler, endpoint: "");

        var result = await sut.QueryAsync(ValidRequest(), Mapped(), "session-1");

        Assert.False(result.Success);
        Assert.Equal("SOAP_ENDPOINT_NOT_CONFIGURED", result.ErrorCode);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task QueryAsync_MissingSession_ReturnsSessionUnavailable()
    {
        var handler = new StubHandler();
        var sut = Create(handler, endpoint: "https://fon.example/rkdb");

        var result = await sut.QueryAsync(ValidRequest(), Mapped(), "  ");

        Assert.False(result.Success);
        Assert.Equal("SESSION_UNAVAILABLE", result.ErrorCode);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task QueryAsync_MissingCredentials_ReturnsProviderError()
    {
        var handler = new StubHandler();
        var sut = Create(
            handler,
            endpoint: "https://fon.example/rkdb",
            credentials: new FinanzOnlineCredentialResolutionResult
            {
                Success = false,
                ErrorCode = "CREDENTIALS_NOT_CONFIGURED",
                ErrorMessage = "missing"
            });

        var result = await sut.QueryAsync(ValidRequest(), Mapped(), "session-1");

        Assert.False(result.Success);
        Assert.Equal("CREDENTIALS_NOT_CONFIGURED", result.ErrorCode);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task QueryAsync_SuccessRc_ReturnsCompletedAndPostsStatusKasse()
    {
        var handler = new StubHandler
        {
            ResponseXml = Envelope("""
                <rkdbResponse xmlns="https://finanzonline.bmf.gv.at/rkdb">
                  <result><rkdbMessage><rc>0</rc><msg>OK</msg></rkdbMessage></result>
                </rkdbResponse>
                """)
        };
        var sut = Create(handler, endpoint: "https://fon.example/rkdb");

        var result = await sut.QueryAsync(ValidRequest(), Mapped(), "session-1");

        Assert.True(result.Success);
        Assert.Equal("completed", result.Status);
        Assert.Equal(1, handler.Calls);
        Assert.Contains("status_kasse", handler.LastBody, StringComparison.Ordinal);
        Assert.Contains("session-1", handler.LastBody, StringComparison.Ordinal);
        Assert.Equal("\"rkdb\"", handler.LastSoapAction);
    }

    [Fact]
    public async Task QueryAsync_AsyncInfo_ReturnsAwaitingProtocol()
    {
        var handler = new StubHandler
        {
            ResponseXml = Envelope("""
                <rkdbResponse xmlns="https://finanzonline.bmf.gv.at/rkdb">
                  <info>Uebermittlung asynchron in Bearbeitung</info>
                  <result><rkdbMessage><rc>OK</rc><msg>queued</msg></rkdbMessage></result>
                </rkdbResponse>
                """)
        };
        var sut = Create(handler, endpoint: "https://fon.example/rkdb");

        var result = await sut.QueryAsync(ValidRequest(), Mapped(), "session-1");

        Assert.True(result.Success);
        Assert.Equal("awaitingprotocol", result.Status);
    }

    [Fact]
    public async Task QueryAsync_ErrorRc_ReturnsFailedProtocol()
    {
        var handler = new StubHandler
        {
            ResponseXml = Envelope("""
                <rkdbResponse xmlns="https://finanzonline.bmf.gv.at/rkdb">
                  <result><rkdbMessage><rc>12</rc><msg>rejected</msg></rkdbMessage></result>
                </rkdbResponse>
                """)
        };
        var sut = Create(handler, endpoint: "https://fon.example/rkdb");

        var result = await sut.QueryAsync(ValidRequest(), Mapped(), "session-1");

        Assert.True(result.Success);
        Assert.Equal("failed", result.Status);
        Assert.Equal("RKDB_PROTOCOL_RC", result.ErrorCode);
        Assert.Contains("12", result.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task QueryAsync_SoapFault_ReturnsSoapFault()
    {
        var handler = new StubHandler
        {
            ResponseXml = Envelope("""
                <soapenv:Fault>
                  <faultstring>session expired</faultstring>
                </soapenv:Fault>
                """)
        };
        var sut = Create(handler, endpoint: "https://fon.example/rkdb");

        var result = await sut.QueryAsync(ValidRequest(), Mapped(), "session-1");

        Assert.False(result.Success);
        Assert.Equal("SOAP_FAULT", result.ErrorCode);
        Assert.Equal("session expired", result.ErrorMessage);
    }

    [Fact]
    public async Task QueryAsync_HttpFailure_ReturnsHttpStatusCode()
    {
        var handler = new StubHandler
        {
            StatusCode = HttpStatusCode.ServiceUnavailable,
            ResponseXml = "upstream unavailable"
        };
        var sut = Create(handler, endpoint: "https://fon.example/rkdb");

        var result = await sut.QueryAsync(ValidRequest(), Mapped(), "session-1");

        Assert.False(result.Success);
        Assert.Equal("HTTP_503", result.ErrorCode);
        Assert.Equal("upstream unavailable", result.ErrorMessage);
    }

    [Fact]
    public async Task QueryAsync_MalformedXml_ReturnsMalformedResponse()
    {
        var handler = new StubHandler { ResponseXml = "<not-xml" };
        var sut = Create(handler, endpoint: "https://fon.example/rkdb");

        var result = await sut.QueryAsync(ValidRequest(), Mapped(), "session-1");

        Assert.False(result.Success);
        Assert.Equal("MALFORMED_RESPONSE", result.ErrorCode);
    }

    [Fact]
    public async Task QueryAsync_MissingRkdbResponse_ReturnsMalformedResponse()
    {
        var handler = new StubHandler { ResponseXml = Envelope("<other/>") };
        var sut = Create(handler, endpoint: "https://fon.example/rkdb");

        var result = await sut.QueryAsync(ValidRequest(), Mapped(), "session-1");

        Assert.False(result.Success);
        Assert.Equal("MALFORMED_RESPONSE", result.ErrorCode);
    }

    [Fact]
    public async Task QueryAsync_HttpRequestException_ReturnsTransientFailure()
    {
        var handler = new StubHandler { Throw = new HttpRequestException("connection reset") };
        var sut = Create(handler, endpoint: "https://fon.example/rkdb");

        var result = await sut.QueryAsync(ValidRequest(), Mapped(), "session-1");

        Assert.False(result.Success);
        Assert.Equal("TRANSIENT_QUERY_FAILURE", result.ErrorCode);
    }

    [Fact]
    public async Task QueryAsync_CompanySettingsBaseUrl_OverridesConfiguredEndpoint()
    {
        var handler = new StubHandler
        {
            ResponseXml = Envelope("""
                <rkdbResponse xmlns="https://finanzonline.bmf.gv.at/rkdb">
                  <result><rkdbMessage><rc>0</rc><msg>OK</msg></rkdbMessage></result>
                </rkdbResponse>
                """)
        };
        var sut = Create(
            handler,
            endpoint: "https://config.example/rkdb",
            companyBaseUrl: "https://company.example/rkdb");

        var result = await sut.QueryAsync(ValidRequest(), Mapped(), "session-1");

        Assert.True(result.Success);
        Assert.Equal("https://company.example/rkdb", handler.LastUri);
    }

    private static SoapFinanzOnlineTransmissionQueryTransport Create(
        StubHandler handler,
        string endpoint,
        FinanzOnlineCredentialResolutionResult? credentials = null,
        string? companyBaseUrl = null)
    {
        var options = new Mock<IOptionsMonitor<FinanzOnlineRegistrierkassenOptions>>();
        options.Setup(o => o.CurrentValue).Returns(new FinanzOnlineRegistrierkassenOptions
        {
            BaseUrl = endpoint,
            SoapNamespace = "https://finanzonline.bmf.gv.at/rkdb",
            SoapAction = "rkdb"
        });

        var connectivity = new Mock<IFinanzOnlineConnectivitySource>();
        connectivity
            .Setup(c => c.GetCompanySettingsSnapshotAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(companyBaseUrl == null
                ? null
                : new FinanzOnlineConnectivitySnapshot { BaseUrl = companyBaseUrl });

        var creds = new Mock<IFinanzOnlineCredentialProvider>();
        creds.Setup(c => c.ResolveAsync(
                It.IsAny<FinanzOnlineIntegrationMode>(),
                It.IsAny<FinanzOnlineScope>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(credentials ?? new FinanzOnlineCredentialResolutionResult
            {
                Success = true,
                Credentials = new FinanzOnlineCredentials
                {
                    Username = "user-1",
                    TelematikId = "tid-1"
                }
            });

        return new SoapFinanzOnlineTransmissionQueryTransport(
            new HttpClient(handler),
            options.Object,
            connectivity.Object,
            creds.Object,
            NullLogger<SoapFinanzOnlineTransmissionQueryTransport>.Instance);
    }

    private static FinanzOnlineTransmissionStatusQueryRequest ValidRequest(string transmissionId = "42") => new()
    {
        Mode = FinanzOnlineIntegrationMode.TEST,
        Scope = new FinanzOnlineScope { TenantId = "t1", RegisterId = "REG-1" },
        Correlation = new FinanzOnlineCorrelationContext { CorrelationId = "corr-1", BusinessKey = "bk-1" },
        TransmissionId = transmissionId,
        RkdbTsErstellungIso = "2026-03-26T12:00:00.000Z",
        RkdbSatzNr = 1
    };

    private static FinanzOnlineMappedCommand Mapped() => new() { OperationName = "status_kasse" };

    private static string Envelope(string body) =>
        $"""
        <soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/">
          <soapenv:Body>
            {body}
          </soapenv:Body>
        </soapenv:Envelope>
        """;

    private sealed class StubHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string LastBody { get; private set; } = "";
        public string? LastUri { get; private set; }
        public string? LastSoapAction { get; private set; }
        public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;
        public string ResponseXml { get; set; } = "";
        public Exception? Throw { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            LastUri = request.RequestUri?.ToString();
            LastSoapAction = request.Headers.TryGetValues("SOAPAction", out var values) ? values.FirstOrDefault() : null;
            LastBody = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            if (Throw != null)
                throw Throw;
            return new HttpResponseMessage(StatusCode)
            {
                Content = new StringContent(ResponseXml, Encoding.UTF8, "text/xml")
            };
        }
    }
}
