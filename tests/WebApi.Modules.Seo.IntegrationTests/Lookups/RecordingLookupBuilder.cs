using System.ComponentModel;
using System.Linq.Expressions;
using soft.square.net.WebApi.Contracts.Lookups;

namespace soft.square.net.WebApi.Modules.Seo.IntegrationTests.Lookups;

/// <summary>
/// Records what a module declares, because the host's lookup engine is internal. <see cref="Recorded{T}.Search"/>
/// composes the declared source the way the engine does: search on the search fields, filters, the declared order, one
/// page. <see cref="Recorded{T}.Resolve"/> parses saved keys back to the key's type, as the engine does.
/// </summary>
public sealed class RecordingLookupBuilder : ILookupBuilder
{
    public Dictionary<string, object> Lookups { get; } = [];

    public ILookupDefinitionBuilder<T> For<T>(string name) where T : class
    {
        var lookup = new Recorded<T>();
        Lookups.Add(name, lookup);
        return lookup;
    }

    public Recorded<T> Get<T>(string name) where T : class => (Recorded<T>)Lookups[name];

    public sealed class Recorded<T> : ILookupDefinitionBuilder<T> where T : class
    {
        public LambdaExpression? KeyExpression { get; private set; }
        public Expression<Func<T, string>>? TextExpression { get; private set; }
        public LambdaExpression? OrderExpression { get; private set; }
        public bool OrderDescending { get; private set; }
        public string[] SearchFields { get; private set; } = [];
        public string[] ColumnFields { get; private set; } = [];
        public List<(string Property, string? Label, string? ValueLookup)> Filters { get; } = [];
        public string? PermissionName { get; private set; }
        public string? LabelText { get; private set; }
        public Func<IServiceProvider, IQueryable<T>>? SourceFactory { get; private set; }

        public ILookupDefinitionBuilder<T> Key<TKey>(Expression<Func<T, TKey>> key) { KeyExpression = key; return this; }
        public ILookupDefinitionBuilder<T> Text(Expression<Func<T, string>> text) { TextExpression = text; return this; }
        public ILookupDefinitionBuilder<T> Text(string culture, Expression<Func<T, string>> text) => this;
        public ILookupDefinitionBuilder<T> TextField(string property) => this;
        public ILookupDefinitionBuilder<T> Render(Func<LookupItem, string> render) => this;
        public ILookupDefinitionBuilder<T> SearchOn(params string[] properties) { SearchFields = properties; return this; }
        public ILookupDefinitionBuilder<T> Where(Expression<Func<T, bool>> predicate) => throw new NotSupportedException();
        public ILookupDefinitionBuilder<T> OrderBy<TValue>(Expression<Func<T, TValue>> order, bool descending = false)
        {
            (OrderExpression, OrderDescending) = (order, descending);
            return this;
        }
        public ILookupDefinitionBuilder<T> ParentField(string property) => throw new NotSupportedException();
        public ILookupDefinitionBuilder<T> Hierarchy(string parentProperty, string? leafProperty = null) => throw new NotSupportedException();
        public ILookupDefinitionBuilder<T> FilterOn(string property, string? label = null, string? valueLookup = null)
        {
            Filters.Add((property, label, valueLookup));
            return this;
        }
        public ILookupDefinitionBuilder<T> Columns(params string[] properties) { ColumnFields = properties; return this; }
        public ILookupDefinitionBuilder<T> FieldLabel(string property, string culture, string label) => this;
        public ILookupDefinitionBuilder<T> ColumnDisplay(string property, string kind) => this;
        public ILookupDefinitionBuilder<T> Permission(string permission) { PermissionName = permission; return this; }
        public ILookupDefinitionBuilder<T> Label(string label, string? description = null) { LabelText = label; return this; }
        public ILookupDefinitionBuilder<T> Source(Func<IServiceProvider, IQueryable<T>> source) { SourceFactory = source; return this; }

        /// <summary>
        /// One page of the source: rows where a search field contains <paramref name="q"/>, those whose
        /// <paramref name="filters"/> properties equal the given values, in the declared order.
        /// </summary>
        public List<T> Search(IServiceProvider services, string? q = null, int take = 20, params (string Property, object Value)[] filters)
        {
            var query = SourceFactory!(services);
            var row = Expression.Parameter(typeof(T), "r");
            if (!string.IsNullOrEmpty(q))
            {
                var contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
                var any = SearchFields
                    .Select(f => (Expression)Expression.Call(Expression.Property(row, f), contains, Expression.Constant(q)))
                    .Aggregate(Expression.OrElse);
                query = query.Where(Expression.Lambda<Func<T, bool>>(any, row));
            }
            foreach (var (property, value) in filters)
            {
                Filters.ShouldContain(f => f.Property == property);
                var member = Expression.Property(row, property);
                query = query.Where(Expression.Lambda<Func<T, bool>>(Expression.Equal(member, Expression.Constant(value, member.Type)), row));
            }
            if (OrderExpression is not null)
            {
                var method = OrderDescending ? nameof(Queryable.OrderByDescending) : nameof(Queryable.OrderBy);
                query = query.Provider.CreateQuery<T>(Expression.Call(typeof(Queryable), method,
                    [typeof(T), OrderExpression.ReturnType], query.Expression, Expression.Quote(OrderExpression)));
            }
            return query.Take(take).ToList();
        }

        /// <summary>Resolving saved keys: the rows whose key is one of <paramref name="keys"/> (parsed to the key's type).</summary>
        public List<T> Resolve(IServiceProvider services, params string[] keys)
        {
            var keyType = KeyExpression!.ReturnType;
            var converter = TypeDescriptor.GetConverter(keyType);
            var parsed = Array.CreateInstance(keyType, keys.Length);
            for (var i = 0; i < keys.Length; i++) parsed.SetValue(converter.ConvertFromInvariantString(keys[i]), i);
            var row = KeyExpression.Parameters[0];
            return SourceFactory!(services).Where(Expression.Lambda<Func<T, bool>>(
                Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [keyType], Expression.Constant(parsed), KeyExpression.Body), row)).ToList();
        }
    }
}
