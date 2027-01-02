namespace BasicLang.Compiler.CodeGen.CPlusPlus
{
    /// <summary>
    /// The C++ runtime of a class's events: <c>Event&lt;std::function&lt;...&gt;&gt;</c>, the handlers
    /// in the order they were added, and <c>Bind</c>, a delegate that remembers which method of which
    /// object it is. <c>std::function</c> has no equality, and RemoveHandler needs one:
    /// <c>AddressOf OnTick</c> written twice is two closures but one handler, as in .NET.
    ///
    /// <para>Raising runs over a copy, so a handler may add or remove handlers. Removing takes the
    /// LAST match, and a handler that is not there is ignored, both as .NET's delegates do.</para>
    ///
    /// <para>Spliced ON DEMAND, for a module that declares an event, in both emission modes.
    /// Include-free: what it uses, the always-spliced bodies already rely on.</para>
    /// </summary>
    public static class CppEventRuntime
    {
        public const string Source = @"#ifndef BASICLANG_EVENT_RUNTIME
#define BASICLANG_EVENT_RUNTIME
namespace BasicLang {

template<class Signature> struct BoundMethod;
template<class R, class... P> struct BoundMethod<R(P...)> {
    std::string method;
    std::shared_ptr<void> target;
    std::function<R(P...)> call;
    R operator()(P... p) const { return call(std::forward<P>(p)...); }
};

template<class Signature, class Closure>
std::function<Signature> Bind(const char* method, std::shared_ptr<void> target, Closure call) {
    return BoundMethod<Signature>{ method, std::move(target), std::move(call) };
}

template<class Delegate> class Event;
template<class R, class... P> class Event<std::function<R(P...)>> {
    using Handler = std::function<R(P...)>;
    std::vector<Handler> handlers;
    static bool Same(const Handler& a, const Handler& b) {
        auto x = a.template target<BoundMethod<R(P...)>>();
        auto y = b.template target<BoundMethod<R(P...)>>();
        return x && y && x->target == y->target && x->method == y->method;
    }
public:
    void Add(const Handler& handler) { if (handler) handlers.push_back(handler); }
    void Remove(const Handler& handler) {
        for (auto i = handlers.size(); i-- > 0;)
            if (Same(handlers[i], handler)) { handlers.erase(handlers.begin() + i); return; }
    }
    template<class... A> void Raise(A&&... a) {
        auto current = handlers;
        for (auto& handler : current) handler(a...);
    }
};

} /* namespace BasicLang */
#endif /* BASICLANG_EVENT_RUNTIME */
";
    }
}
