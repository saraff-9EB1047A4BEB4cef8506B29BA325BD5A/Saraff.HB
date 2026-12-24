using HB.Application;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Contracts;
using Xunit;

namespace HB.Client.Tree.Tests
{
    [Collection(ThemeTestCollection.Name)]
    public sealed class BalancesRefreshTests
    {
        private static readonly object InitGate = new();
        private static bool _initialized;

        [Fact]
        public void RefreshBalances_Unchanged_DoesNotRecreateNodes()
        {
            RunSta(() =>
            {
                using var fixture = new Fixture();
                fixture.Balances.Set(("BYN", 100m), ("USD", 50m));
                var balancesNode = fixture.LoadAndExpand();
                var before = fixture.Tree.GetVisibleChildren(balancesNode).ToList();
                Assert.Equal(new[] { "USD", "BYN" }, before.Select(n => n.Name));
                fixture.Tree.SelectNode(before[1]);

                int calls = fixture.Balances.Calls;
                fixture.Tree.RefreshBalances();

                Assert.Equal(calls + 1, fixture.Balances.Calls);
                var after = fixture.Tree.GetVisibleChildren(balancesNode).ToList();
                Assert.Equal(before.Count, after.Count);
                for (int i = 0; i < before.Count; i++)
                {
                    Assert.Same(before[i], after[i]);
                }

                Assert.Same(before[1], fixture.Tree.SelectedNode);
            });
        }

        [Fact]
        public void RefreshBalances_AmountChanged_UpdatesRowInPlace()
        {
            RunSta(() =>
            {
                using var fixture = new Fixture();
                fixture.Balances.Set(("BYN", 100m), ("USD", 50m));
                var balancesNode = fixture.LoadAndExpand();
                var before = fixture.Tree.GetVisibleChildren(balancesNode).ToList();
                fixture.Tree.SelectNode(before[1]);
                var bynItem = fixture.Tree.GetItemForNode(before[1]);
                Assert.NotNull(bynItem);

                fixture.Balances.Set(("BYN", 120m), ("USD", 50m));
                fixture.Tree.RefreshBalances();

                var after = fixture.Tree.GetVisibleChildren(balancesNode).ToList();
                Assert.Equal(2, after.Count);
                Assert.Same(before[0], after[0]);
                Assert.Equal("BYN", after[1].Name);
                Assert.Equal("120", after[1].Value);
                Assert.Same(bynItem, fixture.Tree.GetItemForNode(after[1]));
                Assert.Same(after[1], fixture.Tree.SelectedNode);
            });
        }

        [Fact]
        public void RefreshBalances_AddedAndRemovedCurrencies_UpdatesRowsAndKeepsSelection()
        {
            RunSta(() =>
            {
                using var fixture = new Fixture();
                fixture.Balances.Set(("BYN", 100m));
                var balancesNode = fixture.LoadAndExpand();
                var before = fixture.Tree.GetVisibleChildren(balancesNode).ToList();
                Assert.Single(before);
                fixture.Tree.SelectNode(before[0]);

                fixture.Balances.Set(("BYN", 100m), ("EUR", 20m), ("USD", 5m));
                fixture.Tree.RefreshBalances();

                var added = fixture.Tree.GetVisibleChildren(balancesNode).ToList();
                Assert.Equal(new[] { "USD", "BYN", "EUR" }, added.Select(n => n.Name));
                Assert.Equal("5", added[0].Value);
                Assert.Equal("100", added[1].Value);
                Assert.Equal("20", added[2].Value);
                Assert.Same(before[0], added[1]);
                Assert.Same(before[0], fixture.Tree.SelectedNode);

                fixture.Balances.Set(("EUR", 25m));
                fixture.Tree.RefreshBalances();

                var removed = fixture.Tree.GetVisibleChildren(balancesNode).ToList();
                var single = Assert.Single(removed);
                Assert.Equal("EUR", single.Name);
                Assert.Equal("25", single.Value);
            });
        }

        [Fact]
        public void RefreshBalances_Collapsed_DoesNotQueryService()
        {
            RunSta(() =>
            {
                using var fixture = new Fixture();
                fixture.Balances.Set(("BYN", 100m), ("USD", 50m));
                var balancesNode = fixture.LoadAndExpand();
                fixture.Tree.Collapse(balancesNode);
                fixture.Balances.ResetCalls();

                fixture.Tree.RefreshBalances();

                Assert.Equal(0, fixture.Balances.Calls);
            });
        }

        [Fact]
        public void RefreshBalances_ServiceFailure_DoesNotThrowOrChangeRows()
        {
            RunSta(() =>
            {
                using var fixture = new Fixture();
                fixture.Balances.Set(("BYN", 100m), ("USD", 50m));
                var balancesNode = fixture.LoadAndExpand();
                var before = fixture.Tree.GetVisibleChildren(balancesNode).ToList();

                fixture.Balances.Throw = true;
                fixture.Tree.RefreshBalances();

                var after = fixture.Tree.GetVisibleChildren(balancesNode).ToList();
                Assert.Equal(before.Count, after.Count);
                for (int i = 0; i < before.Count; i++)
                {
                    Assert.Same(before[i], after[i]);
                }
            });
        }

        private static void RunSta(Action action)
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    lock (InitGate)
                    {
                        if (!_initialized)
                        {
                            System.Windows.Forms.Application.EnableVisualStyles();
                            _initialized = true;
                        }
                    }

                    action();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (error is not null)
            {
                throw new Exception("STA test failed: " + error.Message, error);
            }
        }

        private sealed class Fixture : IDisposable
        {
            public Fixture()
            {
                SessionFactory = new StubSessionFactory(Balances, "USD");
                Context = new HbTreeContext(SessionFactory, "user", string.Empty, SessionFactory.Login("user", string.Empty));
                Tree = new HbTreeControl();
                Tree.CreateControl();
                Root = new TestRoot();
                Tree.LoadTree(Context, Root);
            }

            public FakeCurrencyBalanceService Balances { get; } = new();

            public StubSessionFactory SessionFactory { get; }

            public HbTreeContext Context { get; }

            public HbTreeControl Tree { get; }

            public TestRoot Root { get; }

            public BalancesNode LoadAndExpand()
            {
                var node = Assert.IsType<BalancesNode>(Assert.Single(Tree.GetVisibleChildren(Root)));
                Tree.Expand(node);
                return node;
            }

            public void Dispose()
            {
                Tree.Dispose();
                Context.Dispose();
                SessionFactory.Dispose();
            }
        }

        private sealed class TestRoot : HbTreeNode
        {
            public override string Name => "root";

            public override bool HasChilds => true;

            public override IEnumerable<IHbTreeNode> GetChildren() => new[] { Child(new BalancesNode("work")) };
        }

        private sealed class FakeCurrencyBalanceService : ICurrencyBalanceService
        {
            private List<CurrencyBalance> _balances = new();

            public int Calls { get; private set; }

            public bool Throw { get; set; }

            public void Set(params (string Currency, decimal Amount)[] balances)
            {
                _balances = balances
                    .Select(b => new CurrencyBalance { Currency = b.Currency, Amount = b.Amount })
                    .ToList();
            }

            public void ResetCalls() => Calls = 0;

            public Task<IReadOnlyList<CurrencyBalance>> GetBalancesAsync(DateTime? asOf = null)
            {
                Calls++;
                if (Throw)
                {
                    throw new InvalidOperationException("service failure");
                }

                IReadOnlyList<CurrencyBalance> result = _balances
                    .Select(b => new CurrencyBalance { Currency = b.Currency, Amount = b.Amount })
                    .ToList();
                return Task.FromResult(result);
            }
        }

        private sealed class StubBaseCurrencyService : IBaseCurrencyService
        {
            private readonly string _active;

            public StubBaseCurrencyService(string active)
            {
                _active = active;
            }

            public Task<string?> GetActiveBaseCurrencyAsync() => Task.FromResult<string?>(_active);
        }

        private sealed class StubSessionFactory : IHbSessionFactory
        {
            private readonly ICurrencyBalanceService _balances;
            private readonly IBaseCurrencyService _baseCurrency;

            public StubSessionFactory(ICurrencyBalanceService balances, string activeBaseCurrency)
            {
                _balances = balances;
                _baseCurrency = new StubBaseCurrencyService(activeBaseCurrency);
            }

            public IHbSession Open(string userName, string password, string tablespace) => new StubSession(_balances, _baseCurrency);

            public IHbSession OpenTrusted(string userName, string tablespace) => new StubSession(_balances, _baseCurrency);

            public LoginInfo Login(string userName, string password)
                => new() { Roles = new List<string>(), Tablespaces = new List<string> { "work" } };

            public object GetSystemService(Type serviceType) => throw new NotSupportedException();

            public void Dispose()
            {
            }
        }

        private sealed class StubSession : IHbSession
        {
            private readonly ICurrencyBalanceService _balances;
            private readonly IBaseCurrencyService _baseCurrency;

            public StubSession(ICurrencyBalanceService balances, IBaseCurrencyService baseCurrency)
            {
                _balances = balances;
                _baseCurrency = baseCurrency;
            }

            public object GetService(Type serviceType)
            {
                if (serviceType == typeof(ICurrencyBalanceService))
                {
                    return _balances;
                }

                if (serviceType == typeof(IBaseCurrencyService))
                {
                    return _baseCurrency;
                }

                throw new NotSupportedException();
            }

            public void Dispose()
            {
            }
        }
    }
}
