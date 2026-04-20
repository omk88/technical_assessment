using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SqlBuilder
{
    public class Table
    {
        public string TableName { get; }
        public string Alias { get; }

        public Table(string tableName, string alias = null)
        {
            TableName = tableName;
            Alias = alias;
        }

        public string ToSql() => Alias != null ? $"[{TableName}] AS [{Alias}]" : $"[{TableName}]";
        public string ReferenceName => Alias ?? TableName;
    }

    public class Column
    {
        public Table ParentTable { get; }
        public string ColumnName { get; }
        public string Alias { get; }

        public Column(Table parentTable, string columnName, string alias = null)
        {
            ParentTable = parentTable;
            ColumnName = columnName;
            Alias = alias;
        }

        public string ToSql() => 
            $"[{ParentTable.ReferenceName}].[{ColumnName}]" + (Alias != null ? $" AS [{Alias}]" : "");
    }

    public enum JoinType { Inner, Left, Right, Full }

    public class JoinDefinition
    {
        public JoinType Type { get; set; }
        public Table TargetTable { get; set; }
        public string JoinCondition { get; set; }
    }

    public abstract class QueryCriteria
    {
        public abstract string Render();
        public static QueryCriteria Equals(Column column, object value) => new ComparisonCriteria(column, "=", value);
        public static QueryCriteria Combine(QueryCriteria left, string logicalOperator, QueryCriteria right) 
            => new GroupedCriteria(left, logicalOperator, right);
    }

    public class ComparisonCriteria : QueryCriteria
    {
        private readonly Column _column;
        private readonly string _operator;
        private readonly object _comparisonValue;

        public ComparisonCriteria(Column column, string @operator, object comparisonValue)
        {
            _column = column;
            _operator = @operator;
            _comparisonValue = comparisonValue;
        }

        public override string Render()
        {
            string formattedValue = _comparisonValue is string ? $"'{_comparisonValue}'" : _comparisonValue.ToString();
            return $"{_column.ParentTable.ReferenceName}.{_column.ColumnName} {_operator} {formattedValue}";
        }
    }

    public class GroupedCriteria : QueryCriteria
    {
        private readonly QueryCriteria _leftCriteria;
        private readonly QueryCriteria _rightCriteria;
        private readonly string _logicalOperator;

        public GroupedCriteria(QueryCriteria left, string logicalOperator, QueryCriteria right)
        {
            _leftCriteria = left;
            _rightCriteria = right;
            _logicalOperator = logicalOperator;
        }

        public override string Render() => $"({_leftCriteria.Render()} {_logicalOperator} {_rightCriteria.Render()})";
    }

    public class QueryBuilder
    {
        private Table _rootTable;
        private readonly List<Column> _selectedColumns = new List<Column>();
        private readonly List<JoinDefinition> _joins = new List<JoinDefinition>();
        private QueryCriteria _filterCriteria;

        public QueryBuilder Select(params Column[] columns)
        {
            _selectedColumns.AddRange(columns);
            return this;
        }

        public QueryBuilder From(Table table)
        {
            _rootTable = table;
            return this;
        }

        public QueryBuilder Join(JoinType type, Table target, Column leftSource, Column rightSource)
        {
            var condition = $"[{leftSource.ParentTable.ReferenceName}].[{leftSource.ColumnName}] = " +
                            $"[{rightSource.ParentTable.ReferenceName}].[{rightSource.ColumnName}]";

            _joins.Add(new JoinDefinition { Type = type, TargetTable = target, JoinCondition = condition });
            return this;
        }

        public QueryBuilder Where(QueryCriteria criteria)
        {
            _filterCriteria = criteria;
            return this;
        }

        public string Build()
        {
            var queryScript = new StringBuilder();
            var columnSection = _selectedColumns.Any() 
                ? string.Join(", ", _selectedColumns.Select(c => c.ToSql())) 
                : "*";

            queryScript.AppendLine($"SELECT {columnSection}");
            queryScript.AppendLine($"FROM {_rootTable.ToSql()}");

            foreach (var join in _joins)
            {
                string joinTypeSql = join.Type == JoinType.Inner ? "INNER JOIN" : $"{join.Type.ToString().ToUpper()} OUTER JOIN";
                queryScript.AppendLine($"{joinTypeSql} {join.TargetTable.ToSql()} ON {join.JoinCondition}");
            }

            if (_filterCriteria != null)
            {
                queryScript.AppendLine($"WHERE {_filterCriteria.Render()}");
            }

            return queryScript.ToString().Trim() + ";";
        }
    }

    class Program
    {
        static void Main(string[] args)
        {
            var eventsTable = new Table("Events", "e");
            var attendeeTable = new Table("Attendee", "a");
            var eventAttendeeMap = new Table("EventAttendee", "ea");

            var eventQuery = new QueryBuilder()
                .Select(
                    new Column(eventsTable, "EventName", "Name"),
                    new Column(attendeeTable, "Name", "AttendeeName")
                )
                .From(eventsTable)
                .Join(JoinType.Inner, eventAttendeeMap, new Column(eventsTable, "Id"), new Column(eventAttendeeMap, "EventId"))
                .Join(JoinType.Inner, attendeeTable, new Column(eventAttendeeMap, "AttendeeId"), new Column(attendeeTable, "Id"))
                .Where(QueryCriteria.Combine(
                    QueryCriteria.Equals(new Column(attendeeTable, "Name"), "bob"),
                    "OR",
                    QueryCriteria.Equals(new Column(eventsTable, "Important"), 1)
                ));

            Console.WriteLine("Example 1 (Events):");
            Console.WriteLine(eventQuery.Build());
            
            Console.WriteLine();

            var productsTable = new Table("Products", "p");
            var categoriesTable = new Table("Categories", "cat");
            var historyTable = new Table("PriceHistory", "hist");

            var productQuery = new QueryBuilder()
                .Select(
                    new Column(productsTable, "ProductName"),
                    new Column(categoriesTable, "CategoryName", "Dept")
                )
                .From(productsTable)
                .Join(JoinType.Inner, categoriesTable, new Column(productsTable, "CategoryId"), new Column(categoriesTable, "Id"))
                .Join(JoinType.Left, historyTable, new Column(productsTable, "Id"), new Column(historyTable, "ProductId"))
                .Where(QueryCriteria.Combine(
                    QueryCriteria.Equals(new Column(categoriesTable, "CategoryName"), "Electronics"),
                    "AND",
                    QueryCriteria.Combine(
                        QueryCriteria.Equals(new Column(productsTable, "Discontinued"), 0),
                        "OR",
                        QueryCriteria.Equals(new Column(historyTable, "ChangeReason"), "Sale")
                    )
                ));

            Console.WriteLine("Example 2 (Products):");
            Console.WriteLine(productQuery.Build());
        }
    }
}