using Violens.Compatibility.FiddlerScript;
using Violens.ProxyCore.Http;
using Xunit;

namespace Violens.Compatibility.Tests;

/// <summary>
/// Original snippets, written the way real scripts are (typed vars,
/// <c>class Handlers</c>, <c>static function</c>), run through the
/// preprocessor and Jint together.
/// </summary>
public class FiddlerScriptHostTests
{
    private static CapturedRequest SampleRequest(string method = "GET", string target = "/widgets") =>
        new(method, target, "HTTP/1.1", [("Host", "api.example.com")], []);

    [Fact]
    public void OnExecAction_GetsTheCommandsWordsAndSaysWhetherItHandledThem()
    {
        const string script = """
            class Handlers {
                static function OnExecAction(sParams: String[]): Boolean {
                    switch (sParams[0]) {
                        case "greet":
                            return sParams[1] == "hello world";
                        default:
                            return false;
                    }
                }
            }
            """;
        var host = new FiddlerScriptHost(script);

        Assert.True(host.InvokeOnExecAction(["greet", "hello world"]));
        Assert.False(host.InvokeOnExecAction(["greet", "bye"]));
        Assert.False(host.InvokeOnExecAction(["unknown"]));
    }

    [Fact]
    public void OnExecAction_WithoutTheHandlerIsNotHandled()
    {
        const string script = """
            class Handlers {
                static function OnBeforeRequest(oSession: Session) { }
            }
            """;

        Assert.False(new FiddlerScriptHost(script).InvokeOnExecAction(["anything"]));
    }

    [Fact]
    public void OnBeforeRequest_CanAddARequestHeader()
    {
        const string script = """
            class Handlers {
                static function OnBeforeRequest(oSession: Session) {
                    oSession.oRequest.headers["X-Injected-By-Script"] = "yep";
                }
            }
            """;
        var host = new FiddlerScriptHost(script);
        var exchange = Exchange.ForRequest(1, "api.example.com", SampleRequest());

        host.InvokeOnBeforeRequest(exchange);

        Assert.Equal("yep", exchange.oRequest.headers["X-Injected-By-Script"]);
    }

    [Fact]
    public void OnBeforeRequest_CanReadAUrlAndSetAUiFlag()
    {
        const string script = """
            class Handlers {
                static function OnBeforeRequest(oSession: Session) {
                    if (oSession.uriContains("widgets")) {
                        oSession["ui-color"] = "orange";
                    }
                }
            }
            """;
        var host = new FiddlerScriptHost(script);
        var exchange = Exchange.ForRequest(1, "api.example.com", SampleRequest(target: "/widgets/42"));

        host.InvokeOnBeforeRequest(exchange);

        Assert.Equal("orange", exchange["ui-color"]);
    }

    [Fact]
    public void OnBeforeResponse_CanRewriteTheResponseBody()
    {
        const string script = """
            class Handlers {
                static function OnBeforeResponse(oSession: Session) {
                    if (oSession.HostnameIs("api.example.com")) {
                        oSession.utilSetResponseBody("mocked");
                    }
                }
            }
            """;
        var host = new FiddlerScriptHost(script);
        var exchange = Exchange.ForResponse(1, "api.example.com", SampleRequest(),
            new CapturedResponse("HTTP/1.1", 200, "OK", [], "original"u8.ToArray()));

        host.InvokeOnBeforeResponse(exchange);

        Assert.Equal("mocked", System.Text.Encoding.UTF8.GetString(exchange.responseBodyBytes));
    }

    [Fact]
    public void AScriptWithTypedFieldsAndAttributesStillLoadsAndRunsItsHandler()
    {
        const string script = """
            class Handlers {
                [
                RulesOption("&Example Option")
                ]
                public static var m_ExampleOption: boolean = false;

                static var lastSeenMethod: String = "";

                static function OnBeforeRequest(oSession: Session) {
                    oSession["ui-customcolumn"] = oSession.oRequest.headers["Host"];
                }
            }
            """;
        var host = new FiddlerScriptHost(script);
        var exchange = Exchange.ForRequest(1, "api.example.com", SampleRequest());
        exchange.oRequest.headers["Host"] = "api.example.com";

        host.InvokeOnBeforeRequest(exchange);

        Assert.Equal("api.example.com", exchange["ui-customcolumn"]);
    }

    [Fact]
    public void AScriptInFiddlersBracketlessAttributeStyleLoadsAndReadsFieldsByBareName()
    {
        const string script = """
            class Handlers {
                /*
                  public static BindUIColumn("Commented", 60)
                  function CommentedColumn(oS: Session): String { return ""; }
                */
                public static RulesOption("&Tag Requests")
                BindPref("violens.test.tag")
                var m_Tag: boolean = true;

                RulesString("&Agents", true)
                RulesStringValue(0, "Old (Win95; I)", "Agent/1.0 (Win95; I)")
                public static var sUA: String = "Agent/1.0 (Win95; I)";

                static var hits: int = 0;

                public static ToolsAction("Reset Hits")
                function DoReset() {
                    hits = 0;
                }

                static function OnBeforeRequest(oSession: Session) {
                    var label: String = "x";
                    if (m_Tag) {
                        hits++;
                        oSession["ui-customcolumn"] = sUA + " #" + hits;
                    }
                }
            }
            """;
        var host = new FiddlerScriptHost(script);
        var exchange = Exchange.ForRequest(1, "api.example.com", SampleRequest());

        host.InvokeOnBeforeRequest(exchange);

        Assert.Equal("Agent/1.0 (Win95; I) #1", exchange["ui-customcolumn"]);
        Assert.Equal("m_Tag", Assert.Single(host.Directives.RulesMenuOptions).FieldName);
        Assert.Equal("sUA", Assert.Single(host.Directives.RulesMenuStringOptions).FieldName);
        Assert.Equal("DoReset", Assert.Single(host.Directives.ToolsActions).MethodName);
        Assert.Empty(host.Directives.UIColumns);

        host.SetRulesOptionValue("m_Tag", false);
        host.InvokeToolsAction("DoReset");
        var second = Exchange.ForRequest(2, "api.example.com", SampleRequest());
        host.InvokeOnBeforeRequest(second);

        Assert.Null(second["ui-customcolumn"]);
    }

    [Fact]
    public void AScriptUsingClrInteropCanConstructAStringBuilder()
    {
        const string script = """
            class Handlers {
                static function OnBeforeRequest(oSession: Session) {
                    var sb: System.Text.StringBuilder = new System.Text.StringBuilder();
                    sb.Append("built-by-");
                    sb.Append("clr-interop");
                    oSession["ui-customcolumn"] = sb.ToString();
                }
            }
            """;
        var host = new FiddlerScriptHost(script);
        var exchange = Exchange.ForRequest(1, "api.example.com", SampleRequest());

        host.InvokeOnBeforeRequest(exchange);

        Assert.Equal("built-by-clr-interop", exchange["ui-customcolumn"]);
    }

    [Fact]
    public void HasHandler_IsFalseForAHandlerTheScriptDoesNotDefine()
    {
        const string script = """
            class Handlers {
                static function OnBeforeRequest(oSession: Session) {
                }
            }
            """;
        var host = new FiddlerScriptHost(script);

        Assert.True(host.HasHandler("OnBeforeRequest"));
        Assert.False(host.HasHandler("OnBeforeResponse"));
    }

    [Fact]
    public void InvokingAnUndefinedHandlerIsANoOpRatherThanAnError()
    {
        const string script = """
            class Handlers {
                static function OnBeforeRequest(oSession: Session) {
                }
            }
            """;
        var host = new FiddlerScriptHost(script);
        var exchange = Exchange.ForResponse(1, "api.example.com", SampleRequest(),
            new CapturedResponse("HTTP/1.1", 200, "OK", [], []));

        var ex = Record.Exception(() => host.InvokeOnBeforeResponse(exchange));

        Assert.Null(ex);
    }

    [Fact]
    public void AScriptSyntaxErrorSurfacesAsAFiddlerScriptException()
    {
        const string brokenScript = "class Handlers { static function OnBeforeRequest(oSession: Session) { ";

        Assert.Throws<FiddlerScriptException>(() => new FiddlerScriptHost(brokenScript));
    }

    [Fact]
    public void ARuntimeErrorInAHandlerSurfacesAsAFiddlerScriptException()
    {
        const string script = """
            class Handlers {
                static function OnBeforeRequest(oSession: Session) {
                    oSession.thisMemberDoesNotExist.explode();
                }
            }
            """;
        var host = new FiddlerScriptHost(script);
        var exchange = Exchange.ForRequest(1, "api.example.com", SampleRequest());

        Assert.Throws<FiddlerScriptException>(() => host.InvokeOnBeforeRequest(exchange));
    }

    [Fact]
    public void AlertRoutesThroughTheHostsLogCallbackInsteadOfBlockingOnAUi()
    {
        var messages = new List<string>();
        const string script = """
            class Handlers {
                static function OnBeforeRequest(oSession: Session) {
                    FiddlerObject.alert("hello from script");
                }
            }
            """;
        var host = new FiddlerScriptHost(script, new AppObject(log: messages.Add));
        var exchange = Exchange.ForRequest(1, "api.example.com", SampleRequest());

        host.InvokeOnBeforeRequest(exchange);

        Assert.Contains(messages, m => m.Contains("hello from script"));
    }
}
