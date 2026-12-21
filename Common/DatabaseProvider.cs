// =============================================================================
// GPAL - Generally Positive Automation Library
// Copyright © 2026 Software Decisions, Inc. All rights reserved.
//
// This file is part of GPAL.
// Licensed under the Apache License, Version 2.0
//
// Primary development, architecture, and vision by Michael B. Vederman,
// CEO of Software Decisions, Inc., Texas.
//
// Internal development maintained privately.
// Public releases appear on GitHub: https://github.com/SoftwareDecisionsInc/GPAL.
//
// See LICENSE for full terms.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using static GenerallyPositive.Enums;

namespace GenerallyPositive
{
    /// <summary>
    /// Connects GPAL.Database to one kind of database. SQL Server is built in; SQLite, MySQL and PostgreSQL come in
    /// the GPAL.SQLite, GPAL.MySQL and GPAL.PostgreSQL packages, each registered once at startup with
    /// <see cref="GPAL.RegisterDatabaseProvider"/>, so GPAL carries none of their libraries unless a workflow needs
    /// them. WithDatabaseType picks the provider; a chain that names none uses SQL Server.
    /// </summary>
    public abstract class DatabaseProvider
    {
        /// <summary>The database type this provider connects to</summary>
        public abstract DatabaseType DatabaseType { get; }

        /// <summary>A new, unopened connection</summary>
        /// <param name="connectionString">The connection string</param>
        /// <returns>The connection</returns>
        public abstract DbConnection NewConnection(string connectionString);

        /// <summary>
        /// A new, unopened connection for a session Open() holds, where every call must reach the same server session.
        /// The same as NewConnection unless the client reconnects a dropped connection by itself, which would lose the
        /// session without GPAL knowing.
        /// </summary>
        /// <param name="connectionString">The connection string</param>
        /// <returns>The connection</returns>
        public virtual DbConnection NewSessionConnection(string connectionString)
        {
            return NewConnection(connectionString);
        }

        /// <summary>The connection string WithServerName, WithDatabaseName, WithUsername and WithPassword make</summary>
        /// <param name="serverName">The server; null when none was set</param>
        /// <param name="databaseName">The database; for SQLite, the database file</param>
        /// <param name="userName">The user; null when none was set</param>
        /// <param name="password">The password; null when none was set</param>
        /// <returns>The connection string</returns>
        public abstract string ConnectionStringFor(string serverName, string databaseName, string userName, string password);

        /// <summary>True when the database runs stored procedures; SQLite has none</summary>
        public virtual bool HasStoredProcedures => true;

        /// <summary>True when a stored procedure hands back a return value, as on SQL Server; MySQL and PostgreSQL procedures have none</summary>
        public virtual bool HasReturnValues => false;

        /// <summary>True when the database takes a whole table as one parameter, as SQL Server does</summary>
        public virtual bool HasTableParameters => false;

        /// <summary>
        /// True when a column's values may be of different types from row to row, as in SQLite, so a DataTable read
        /// from it holds each value as it came rather than one type per column
        /// </summary>
        public virtual bool HasLooseColumnTypes => false;

        /// <summary>The read a chain with only WithTableName runs</summary>
        /// <param name="tableName">The table</param>
        /// <param name="rowCount">The most rows to read; -1 for all of them</param>
        /// <returns>The SELECT</returns>
        public virtual string SelectFrom(string tableName, int rowCount)
        {
            return $"SELECT * FROM {tableName}" + (-1 != rowCount ? $" LIMIT {rowCount}" : "");
        }

        /// <summary>Adds a typed parameter to a command</summary>
        /// <param name="command">The command</param>
        /// <param name="name">The parameter's name, with its @</param>
        /// <param name="type">The type the parameter was declared with</param>
        /// <param name="length">The declared length; 0 when none was given</param>
        /// <param name="precision">The declared precision; 0 when none was given</param>
        /// <param name="scale">The declared scale; 0 when none was given</param>
        /// <param name="value">The value, already converted to the type, or DBNull</param>
        public virtual void AddParameter(DbCommand command, string name, SqlDbType type, int length, int precision, int scale, object value)
        {
            DbParameter parameter = command.CreateParameter();

            parameter.ParameterName = name;
            parameter.DbType = DbTypeOf(type);

            if (0 < length)
                parameter.Size = length;

            if (0 < precision)
                parameter.Precision = (byte)precision;

            if (0 < scale)
                parameter.Scale = (byte)scale;

            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        /// <summary>Adds a parameter by name only, its type left to the database, as stored procedures are usually called</summary>
        /// <param name="command">The command</param>
        /// <param name="name">The parameter's name, as given</param>
        /// <param name="value">The value as text, or DBNull</param>
        public virtual void AddParameter(DbCommand command, string name, object value)
        {
            DbParameter parameter = command.CreateParameter();

            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        /// <summary>
        /// Makes a parameter just added one the procedure hands a value back through. One given a value goes in and
        /// comes back, as INOUT; one with no value only comes back.
        /// </summary>
        /// <param name="parameter">The parameter</param>
        /// <param name="hasValue">True when a value was given for it</param>
        public virtual void MarkOutput(DbParameter parameter, bool hasValue)
        {
            parameter.Direction = true == hasValue ? ParameterDirection.InputOutput : ParameterDirection.Output;
        }

        /// <summary>The database's own number for an error; 0 when it has none</summary>
        /// <param name="ex">The exception thrown</param>
        /// <returns>The error number</returns>
        public virtual int ErrorNumber(Exception ex)
        {
            return ex is DbException dbException ? dbException.ErrorCode : 0;
        }

        /// <summary>
        /// Has the command add the rows each statement affects to the list as it runs. A provider that cannot leaves
        /// the list alone and returns false, and each run's total is added instead.
        /// </summary>
        /// <param name="command">The command about to run</param>
        /// <param name="counts">The list to add to</param>
        /// <returns>True when the command adds the counts itself</returns>
        public virtual bool CountStatements(DbCommand command, List<int> counts)
        {
            return false;
        }

        /// <summary>
        /// Runs the command and adds every result set it returns to the DataSet, as Table, Table1 and so on, with
        /// columns named as a data adapter names them: an unnamed column is Column1, Column2, and a repeated name gets
        /// 1, 2 after it.
        /// </summary>
        /// <param name="command">The command to run</param>
        /// <param name="dataSet">The DataSet to fill</param>
        public virtual void Fill(DbCommand command, DataSet dataSet)
        {
            DbProviderFactory factory = DbProviderFactories.GetFactory(command.Connection);
            DbDataAdapter adapter = factory?.CreateDataAdapter();

            if (null != adapter)
            {
                using (adapter)
                {
                    adapter.SelectCommand = command;
                    adapter.Fill(dataSet);
                }
            }
            else
                FillFromReader(command, dataSet, HasLooseColumnTypes);
        }

        /// <summary>The DbType a declared type is sent as, for databases other than SQL Server</summary>
        /// <param name="type">The declared type</param>
        /// <returns>The DbType</returns>
        protected static DbType DbTypeOf(SqlDbType type)
        {
            DbType retVal;

            switch (type)
            {
                case SqlDbType.Char:
                case SqlDbType.VarChar:
                case SqlDbType.Text:
                    retVal = DbType.AnsiString;
                    break;
                case SqlDbType.Date:
                    retVal = DbType.Date;
                    break;
                case SqlDbType.DateTime:
                case SqlDbType.SmallDateTime:
                    retVal = DbType.DateTime;
                    break;
                case SqlDbType.DateTime2:
                    retVal = DbType.DateTime2;
                    break;
                case SqlDbType.DateTimeOffset:
                    retVal = DbType.DateTimeOffset;
                    break;
                case SqlDbType.Time:
                    retVal = DbType.Time;
                    break;
                case SqlDbType.Decimal:
                    retVal = DbType.Decimal;
                    break;
                case SqlDbType.Money:
                case SqlDbType.SmallMoney:
                    retVal = DbType.Currency;
                    break;
                case SqlDbType.Float:
                    retVal = DbType.Double;
                    break;
                case SqlDbType.Real:
                    retVal = DbType.Single;
                    break;
                case SqlDbType.Bit:
                    retVal = DbType.Boolean;
                    break;
                case SqlDbType.TinyInt:
                    retVal = DbType.Byte;
                    break;
                case SqlDbType.SmallInt:
                    retVal = DbType.Int16;
                    break;
                case SqlDbType.Int:
                    retVal = DbType.Int32;
                    break;
                case SqlDbType.BigInt:
                    retVal = DbType.Int64;
                    break;
                case SqlDbType.UniqueIdentifier:
                    retVal = DbType.Guid;
                    break;
                case SqlDbType.Image:
                case SqlDbType.VarBinary:
                case SqlDbType.Binary:
                case SqlDbType.Timestamp:
                    retVal = DbType.Binary;
                    break;
                case SqlDbType.Variant:
                    retVal = DbType.Object;
                    break;
                default:
                    retVal = DbType.String;
                    break;
            }

            return retVal;
        }

        // Reads every result set off a reader, for a database with no data adapter
        private static void FillFromReader(DbCommand command, DataSet dataSet, bool looseColumnTypes)
        {
            using (DbDataReader reader = command.ExecuteReader())
            {
                bool more = true;

                while (true == more)
                {
                    // a statement that returns no rows, such as an INSERT before a SELECT, has no columns and is not a
                    // result set
                    if (0 < reader.FieldCount)
                    {
                        DataTable table = new DataTable(0 == dataSet.Tables.Count ? "Table" : $"Table{dataSet.Tables.Count}");
                        int unnamed = 0;

                        for (int column = 0; column < reader.FieldCount; column++)
                        {
                            string name = reader.GetName(column);

                            if (true == string.IsNullOrEmpty(name))
                                name = $"Column{++unnamed}";

                            string unique = name;

                            for (int repeat = 1; true == table.Columns.Contains(unique); repeat++)
                                unique = $"{name}{repeat}";

                            table.Columns.Add(unique, true == looseColumnTypes ? typeof(object) : reader.GetFieldType(column));
                        }

                        object[] values = new object[reader.FieldCount];

                        while (true == reader.Read())
                        {
                            reader.GetValues(values);
                            table.Rows.Add(values);
                        }

                        dataSet.Tables.Add(table);
                    }

                    more = reader.NextResult();
                }
            }
        }
    }

    /// <summary>
    /// SQL Server, built into GPAL, through Microsoft.Data.SqlClient.
    /// </summary>
    internal sealed class SqlServerProvider : DatabaseProvider
    {
        public override DatabaseType DatabaseType => DatabaseType.SQLServer;

        public override bool HasTableParameters => true;

        public override bool HasReturnValues => true;

        // Opens a connection string with System.Data.SqlClient's behavior on Microsoft.Data.SqlClient.
        // - Asynchronous Processing (or Async) and Context Connection are taken out: this client always allows
        //   asynchronous calls, a context connection exists only inside SQL Server itself, and it rejects both keywords.
        // - Without Encrypt, the connection is encrypted only when the server requires it, and then without checking
        //   the server's certificate unless TrustServerCertificate says to. This client otherwise encrypts every
        //   connection and refuses a certificate the machine does not trust, such as a local SQL Server Express's.
        // A connection string that sets Encrypt gets what it sets.
        public override DbConnection NewConnection(string connectionString)
        {
            DbConnectionStringBuilder given = new DbConnectionStringBuilder { ConnectionString = connectionString };

            foreach (string unsupported in new[] { "Asynchronous Processing", "Async", "Context Connection" })
                given.Remove(unsupported);

            SqlConnectionStringBuilder builder = new SqlConnectionStringBuilder(given.ConnectionString);

            if (false == given.ContainsKey("Encrypt"))
            {
                builder.Encrypt = SqlConnectionEncryptOption.Optional;

                if (false == given.ContainsKey("TrustServerCertificate") && false == given.ContainsKey("Trust Server Certificate"))
                    builder.TrustServerCertificate = true;
            }

            return new SqlConnection(builder.ConnectionString);
        }

        // This client quietly reconnects a dropped connection, which would lose a held session's temp tables without a
        // word, so a held session turns that off and the loss is reported. On Azure SQL the same setting also retries a
        // first connect that fails briefly, so a held session there gets no such retry. A connection string that sets
        // ConnectRetryCount gets what it sets.
        public override DbConnection NewSessionConnection(string connectionString)
        {
            DbConnection retVal = NewConnection(connectionString);
            DbConnectionStringBuilder given = new DbConnectionStringBuilder { ConnectionString = connectionString };

            if (false == given.ContainsKey("ConnectRetryCount") && false == given.ContainsKey("Connect Retry Count"))
                retVal.ConnectionString = new SqlConnectionStringBuilder(retVal.ConnectionString) { ConnectRetryCount = 0 }.ConnectionString;

            return retVal;
        }

        public override string ConnectionStringFor(string serverName, string databaseName, string userName, string password)
        {
            string retVal = $"Data Source={serverName};Initial Catalog={databaseName};";

            if (null == userName)
                retVal += "Integrated Security=true;";
            else
                retVal += $"User id={userName};password={password};";

            return retVal;
        }

        public override string SelectFrom(string tableName, int rowCount)
        {
            return "Select " + (-1 != rowCount ? $"TOP({rowCount}) " : "") + $"* from {tableName}";
        }

        public override void AddParameter(DbCommand command, string name, SqlDbType type, int length, int precision, int scale, object value)
        {
            SqlParameter sqlParameter = ((SqlCommand)command).Parameters.Add(name, type, length);

            // Send the declared precision and scale. At zero the provider takes them from each value, so rows could be
            // sent differently.
            if (0 < precision)
                sqlParameter.Precision = (byte)precision;

            if (0 < scale)
                sqlParameter.Scale = (byte)scale;

            sqlParameter.Value = value;
        }

        public override void AddParameter(DbCommand command, string name, object value)
        {
            ((SqlCommand)command).Parameters.Add(new SqlParameter(name, value));
        }

        public override int ErrorNumber(Exception ex)
        {
            return ex is SqlException sqlException ? sqlException.Number : 0;
        }

        // A text parameter that comes back needs a size, and none was given, so it takes the largest the type holds
        public override void MarkOutput(DbParameter parameter, bool hasValue)
        {
            base.MarkOutput(parameter, hasValue);

            SqlDbType type = ((SqlParameter)parameter).SqlDbType;

            if (0 == parameter.Size && (SqlDbType.VarChar == type || SqlDbType.NVarChar == type || SqlDbType.Char == type || SqlDbType.NChar == type))
                parameter.Size = -1;
        }

        public override bool CountStatements(DbCommand command, List<int> counts)
        {
            ((SqlCommand)command).StatementCompleted += (s, e) => counts.Add(e.RecordCount);

            return true;
        }

        public override void Fill(DbCommand command, DataSet dataSet)
        {
            using (SqlDataAdapter adapter = new SqlDataAdapter((SqlCommand)command))
                adapter.Fill(dataSet);
        }
    }
}
