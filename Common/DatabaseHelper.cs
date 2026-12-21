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
using System.Linq;
using static GenerallyPositive.Enums;

namespace GenerallyPositive
{
    internal class DatabaseHelper
    {
        /// <summary>
        /// The provider that opened the connection while one is held, so a type changed while a transaction keeps it
        /// open cannot pair one database's commands with another's connection. Otherwise the provider for the chain's
        /// database type: SQL Server when none was set, or the one its package registered; null when that package
        /// was not registered.
        /// </summary>
        /// <param name="databaseSettings">Settings holding the database type.</param>
        /// <returns>The provider, or null.</returns>
        private static DatabaseProvider ProviderFor(DatabaseSettings databaseSettings)
        {
            return null != databaseSettings.Connection && null != databaseSettings.Provider
                ? databaseSettings.Provider
                : GPAL.DatabaseProviderFor(DatabaseType.NotSet == databaseSettings.DatabaseType ? DatabaseType.SQLServer : databaseSettings.DatabaseType);
        }

        public static DbConnection OpenConnection(DatabaseSettings databaseSettings)
        {
            // A connection that failed to open, or that the server dropped, stays closed. Drop it and open a new one,
            // so the next call works once the server is back. Not while a transaction is open; a new connection would
            // silently lose it.
            if (null != databaseSettings.Connection && ConnectionState.Open != databaseSettings.Connection.State && null == databaseSettings.SqlTransaction)
            {
                // the session Open() held is gone with it, so say so rather than carry on as if nothing happened
                if (null != databaseSettings.OpenedAt)
                    GPAL.PublishSimpleEvent(GPALEventType.WARNING,
                        $"The connection Open() held on [{databaseSettings.DatabaseName}] is closed, so a new one is opened. Temp tables and session settings from before are gone",
                        databaseSettings.Database, GPALObjectType.Database);

                databaseSettings.Connection.Dispose();
                databaseSettings.Connection = null;
            }

            if (null == databaseSettings.Connection)
            {
                try
                {
                    DatabaseProvider provider = ProviderFor(databaseSettings);

                    if (null == provider)
                        GPAL.PublishSimpleEvent(GPALEventType.ERROR,
                            $"[{databaseSettings.DatabaseType}] needs the [GPAL.{databaseSettings.DatabaseType}] package, registered once at startup with [GPAL{databaseSettings.DatabaseType}.Register()]",
                            databaseSettings.Database, GPALObjectType.Database);
                    else
                    {
                        // from the parts when there is no connection string: SQLite needs the file's name, the others,
                        // SQL Server when no type was set, a server name
                        bool hasParts = DatabaseType.SQLite == databaseSettings.DatabaseType ? null != databaseSettings.DatabaseName : null != databaseSettings.ServerName;
                        string connectionString = null != databaseSettings.ConnectionString ? databaseSettings.ConnectionString
                            : true == hasParts ? provider.ConnectionStringFor(databaseSettings.ServerName,
                                databaseSettings.DatabaseName, databaseSettings.UserName, databaseSettings.Password)
                            : null;

                        // a session Open() holds must stay one server session, or say when it is lost
                        if (null != connectionString)
                            databaseSettings.Connection = null != databaseSettings.OpenedAt
                                ? provider.NewSessionConnection(connectionString)
                                : provider.NewConnection(connectionString);
                    }

                    // the commands on this connection are built by the provider that opened it
                    databaseSettings.Provider = provider;

                    // No connection string and no parts to build one from: nothing to open.
                    if (null != provider && null == databaseSettings.Connection)
                        GPAL.PublishSimpleEvent(GPALEventType.ERROR,
                            "Nothing said what to connect to. Set .WithConnectionString, a server name for SQL Server, MySQL or PostgreSQL, or a database name for SQLite",
                            databaseSettings.Database, GPALObjectType.Database);
                    else if (null != databaseSettings.Connection)
                        databaseSettings.Connection.Open();
                }
                catch (Exception ex)
                {
                    // Never opened, so there is no session to lose. Let it go before the error callback runs, so a call
                    // the callback makes, and the next call, start clean.
                    if (null != databaseSettings.Connection && ConnectionState.Open != databaseSettings.Connection.State)
                    {
                        databaseSettings.Connection.Dispose();
                        databaseSettings.Connection = null;
                    }

                    RecordFailure(databaseSettings, ex, $"Unable to open a connection to [{databaseSettings.DatabaseName}] on [{databaseSettings.ServerName}]", null, null, -1);
                }
            }
            return databaseSettings.Connection;
        }
        public static void Close(DatabaseSettings databaseSettings)
        {
            // Do not close a connection with an open transaction; that rolls it back. Open() keeps it until Close(). A
            // failure has already closed it.
            if (null == databaseSettings.SqlTransaction && null == databaseSettings.OpenedAt && null != databaseSettings.Connection)
            {
                databaseSettings.Connection.Close();
                databaseSettings.Connection = null;
            }
        }

        /// <summary>
        /// Rolls back any open transaction, ends Open(), then closes and disposes the connection. Settings are kept, so
        /// the next call opens a new connection.
        /// </summary>
        /// <param name="databaseSettings">The database to release.</param>
        public static void CloseEverything(DatabaseSettings databaseSettings)
        {
            databaseSettings.OpenedAt = null;

            RollBack(databaseSettings, false);

            if (null != databaseSettings.Connection)
            {
                if (ConnectionState.Closed != databaseSettings.Connection.State)
                    databaseSettings.Connection.Close();

                databaseSettings.Connection.Dispose();
                databaseSettings.Connection = null;
            }
        }

        /// <summary>
        /// Rolls back the open transaction, if there is one. A transaction already ended, by a dropped connection or by
        /// the server after a deadlock, has nothing to roll back and is skipped; the failure that ended it has already
        /// been published. A rollback that still fails is published, unless it runs because of a failure already
        /// published, which is its cause. The transaction is let go either way, so Close and Dispose always finish.
        /// </summary>
        /// <param name="databaseSettings">The database holding the transaction.</param>
        /// <param name="afterFailure">True when a failure already published is why the transaction is rolled back.</param>
        public static void RollBack(DatabaseSettings databaseSettings, bool afterFailure)
        {
            try
            {
                // an ended transaction has no connection, or one that is no longer open
                if (null != databaseSettings.SqlTransaction?.Connection && ConnectionState.Open == databaseSettings.SqlTransaction.Connection.State)
                    databaseSettings.SqlTransaction.Rollback();
            }
            catch (Exception ex)
            {
                if (false == afterFailure)
                    GPAL.PublishSimpleEvent(GPALEventType.EXCEPTION, $"Unable to roll back the transaction on [{databaseSettings.DatabaseName}]",
                        databaseSettings.Database, GPALObjectType.Database, ex);
            }

            databaseSettings.SqlTransaction = null;
        }
        /// <summary>
        /// Sets the command timeout (only when asked; otherwise the provider default) and the transaction, which a
        /// connection with a pending transaction requires.
        /// </summary>
        /// <param name="databaseSettings">Settings holding the timeout and the transaction.</param>
        /// <param name="command">The command about to run.</param>
        private static void PrepareCommand(DatabaseSettings databaseSettings, DbCommand command)
        {
            if (null != command)
            {
                if (0 <= databaseSettings.CommandTimeoutSeconds)
                    command.CommandTimeout = databaseSettings.CommandTimeoutSeconds;

                if (null != databaseSettings.SqlTransaction)
                    command.Transaction = databaseSettings.SqlTransaction;
            }
        }

        /// <summary>
        /// Adds one parameter with the length, precision and scale from its definition. Reads and writes both use this.
        /// </summary>
        /// <param name="command">The command to add the parameter to.</param>
        /// <param name="databaseColumn">The parameter definition.</param>
        /// <param name="parameterValue">The value as text; converted to the parameter's type here.</param>
        /// <param name="provider">The provider the command runs on.</param>
        private static void AddParameter(DbCommand command, DatabaseSettings.DatabaseColumn databaseColumn, string parameterValue, DatabaseProvider provider)
        {
            // an output given no value only comes back, so it is sent as a null without the empty value warning
            object value = null != databaseColumn.Output && string.IsNullOrEmpty(parameterValue)
                ? DBNull.Value
                : ReturnParameterOfType(parameterValue, databaseColumn.ColumnType);

            provider.AddParameter(command, $"@{databaseColumn.ColumnName}", databaseColumn.ColumnType, databaseColumn.ColumnLength,
                databaseColumn.ColumnPrecision, databaseColumn.ColumnScale, value);

            if (null != databaseColumn.Output)
                provider.MarkOutput(command.Parameters[command.Parameters.Count - 1], DBNull.Value != value);
        }

        /// <summary>
        /// Empties what every output and the return value hold, before a run fills them again.
        /// </summary>
        /// <param name="databaseSettings">Settings holding the outputs.</param>
        private static void ClearOutputs(DatabaseSettings databaseSettings)
        {
            foreach (DatabaseSettings.DatabaseColumn databaseColumn in databaseSettings.ColumnList.Where(column => null != column.Output))
                databaseColumn.Output.Values.Clear();

            databaseSettings.ReturnValue?.Values.Clear();
        }

        /// <summary>
        /// Publishes when a return value was asked for where none comes back: a database whose procedures have none, or
        /// a command that is not a stored procedure.
        /// </summary>
        /// <param name="databaseSettings">Settings holding the return value.</param>
        /// <param name="commandType">The type of the command about to run.</param>
        /// <param name="provider">The provider the command runs on.</param>
        private static void CheckReturnValue(DatabaseSettings databaseSettings, CommandType commandType, DatabaseProvider provider)
        {
            if (null != databaseSettings.ReturnValue && false == provider.HasReturnValues)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING,
                    $"[{databaseSettings.DatabaseType}] procedures have no return value, so [{databaseSettings.ReturnValue.Name}] stays empty",
                    databaseSettings.Database, GPALObjectType.Database);
            else if (null != databaseSettings.ReturnValue && CommandType.StoredProcedure != commandType)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING,
                    $"Only a stored procedure hands back a return value, so [{databaseSettings.ReturnValue.Name}] stays empty",
                    databaseSettings.Database, GPALObjectType.Database);
        }

        /// <summary>
        /// Adds the parameter the return value comes back in, when one was asked for and the command is a stored
        /// procedure on a database whose procedures have one.
        /// </summary>
        /// <param name="databaseSettings">Settings holding the return value.</param>
        /// <param name="command">The command about to run.</param>
        /// <param name="provider">The provider the command runs on.</param>
        private static void AddReturnValue(DatabaseSettings databaseSettings, DbCommand command, DatabaseProvider provider)
        {
            if (null != databaseSettings.ReturnValue && true == provider.HasReturnValues && CommandType.StoredProcedure == command.CommandType)
            {
                DbParameter parameter = command.CreateParameter();

                parameter.ParameterName = "@RETURN_VALUE";
                parameter.DbType = DbType.Int32;
                parameter.Direction = ParameterDirection.ReturnValue;
                command.Parameters.Add(parameter);
            }
        }

        /// <summary>
        /// Adds what each output and the return value came back with, as text, once the command has run and its rows
        /// have been read.
        /// </summary>
        /// <param name="databaseSettings">Settings holding the outputs.</param>
        /// <param name="command">The command that ran.</param>
        private static void CollectOutputs(DatabaseSettings databaseSettings, DbCommand command)
        {
            foreach (DbParameter parameter in command.Parameters)
            {
                DatabaseOutput output = ParameterDirection.ReturnValue == parameter.Direction
                    ? databaseSettings.ReturnValue
                    : ParameterDirection.Input == parameter.Direction
                        ? null
                        : databaseSettings.ColumnList.FirstOrDefault(column => $"@{column.ColumnName}" == parameter.ParameterName)?.Output;

                output?.Values.Add(DBNull.Value == parameter.Value ? null : parameter.Value?.ToString());
            }
        }

        /// <summary>
        /// Adds the read's one row of parameters: the grid's first row, none when the grid has no rows, or the values
        /// added one at a time when no grid was given. Uses typed definitions if any, otherwise names.
        /// </summary>
        /// <param name="databaseSettings">Settings holding the parameters.</param>
        /// <param name="command">The command about to run; null when there is nothing to read.</param>
        private static void AddReadParameters(DatabaseSettings databaseSettings, DbCommand command)
        {
            DatabaseProvider provider = ProviderFor(databaseSettings);
            List<string> values = databaseSettings.ParametersList;

            if (null != databaseSettings.ParametersGrid)
                values = 0 < databaseSettings.ParametersGrid.Rows ? new List<string>(databaseSettings.ParametersGrid[0]) : null;

            // an output comes back even when no value goes in, so it is added without one
            bool hasOutputs = true == databaseSettings.ColumnList.Any(column => null != column.Output);

            if (null != command && (0 < (values?.Count ?? 0) || true == hasOutputs))
                AddRowParameters(databaseSettings, command, values, provider);
        }

        /// <summary>
        /// Adds one row of values as the command's parameters: by the typed definitions when there are any, otherwise
        /// by the names WithParameterName gave, in order, as stored procedures are usually called; the server converts
        /// the text values.
        /// </summary>
        /// <param name="databaseSettings">Settings holding the parameter definitions and names.</param>
        /// <param name="command">The command about to run.</param>
        /// <param name="values">The row's values; null when there are none.</param>
        /// <param name="provider">The provider the command runs on.</param>
        private static void AddRowParameters(DatabaseSettings databaseSettings, DbCommand command, List<string> values, DatabaseProvider provider)
        {
            int valueCount = values?.Count ?? 0;

            if (0 < databaseSettings.ColumnList.Count)
            {
                foreach (DatabaseSettings.DatabaseColumn databaseColumn in databaseSettings.ColumnList)
                {
                    int columnIndex = databaseSettings.ColumnList.IndexOf(databaseColumn);

                    AddParameter(command, databaseColumn, valueCount > columnIndex ? values[columnIndex] : null, provider);
                }
            }
            else
            {
                int valueIndex = 0;

                foreach (string parameterName in databaseSettings.ParameterNamesList)
                {
                    provider.AddParameter(command, parameterName,
                        valueCount > valueIndex && null != values[valueIndex] ? (object)values[valueIndex] : DBNull.Value);

                    valueIndex++;
                }
            }
        }

        /// <summary>
        /// Builds the read command from the first of StoredProcedure, SqlCommand, ReadSQL or TableName that is set, and
        /// adds the parameters. Used for both result sets and single values.
        /// </summary>
        /// <param name="databaseSettings">Settings saying what to read.</param>
        /// <param name="sqlConnection">The open connection to run it on.</param>
        /// <returns>The command, or null when nothing says what to read.</returns>
        private static DbCommand BuildReadCommand(DatabaseSettings databaseSettings, DbConnection sqlConnection)
        {
            DbCommand cmd = null;

            // The verb's sql (.WithReadAs and the like) wins. It is used for this command only, so a stored procedure
            // the caller set is kept for later calls.
            if (false == string.IsNullOrWhiteSpace(databaseSettings.VerbSQL))
                cmd = NewCommand(sqlConnection, databaseSettings.VerbSQL, CommandType.Text);
            // A stored procedure and a sql command share a field, so check SqlCommandType.
            else if (CommandType.StoredProcedure == databaseSettings.SqlCommandType && null != databaseSettings.StoredProcedure)
                cmd = NewCommand(sqlConnection, databaseSettings.StoredProcedure, CommandType.StoredProcedure);
            else if (null != databaseSettings.SqlCommand)
                cmd = NewCommand(sqlConnection, databaseSettings.SqlCommand, databaseSettings.SqlCommandType);
            else if (null != databaseSettings.ReadSQL)
                cmd = NewCommand(sqlConnection, databaseSettings.ReadSQL, databaseSettings.SqlCommandType);
            else if (null != databaseSettings.TableName)
                cmd = NewCommand(sqlConnection, ProviderFor(databaseSettings).SelectFrom(databaseSettings.TableName, databaseSettings.RowCount), CommandType.Text);

            AddReadParameters(databaseSettings, cmd);

            if (null != cmd)
            {
                CheckReturnValue(databaseSettings, cmd.CommandType, ProviderFor(databaseSettings));
                AddReturnValue(databaseSettings, cmd, ProviderFor(databaseSettings));
            }

            PrepareCommand(databaseSettings, cmd);

            return cmd;
        }

        /// <summary>
        /// A new command on the connection.
        /// </summary>
        /// <param name="connection">The open connection.</param>
        /// <param name="text">The sql, or the stored procedure's name.</param>
        /// <param name="commandType">Text or StoredProcedure.</param>
        /// <returns>The command.</returns>
        private static DbCommand NewCommand(DbConnection connection, string text, CommandType commandType)
        {
            DbCommand retVal = connection.CreateCommand();

            retVal.CommandText = text;
            retVal.CommandType = commandType;

            return retVal;
        }

        /// <summary>
        /// Publishes that the database has no stored procedures, so the one asked for was not run.
        /// </summary>
        /// <param name="databaseSettings">Settings naming the stored procedure.</param>
        private static void NoStoredProcedures(DatabaseSettings databaseSettings)
        {
            GPAL.PublishSimpleEvent(GPALEventType.ERROR,
                $"[{databaseSettings.DatabaseType}] has no stored procedures, so [{databaseSettings.StoredProcedure}] was not run. Use .WithSQLCommand",
                databaseSettings.Database, GPALObjectType.Database);
        }

        /// <summary>
        /// Returns the command a read will run, or null when the connection did not open (already published) or nothing
        /// says what to read.
        /// </summary>
        /// <param name="databaseSettings">Settings saying what to read, holding the connection.</param>
        /// <param name="sqlConnection">The connection the read would run on.</param>
        /// <returns>The command to run; null when there is nothing to run.</returns>
        private static DbCommand ReadCommandOrNothing(DatabaseSettings databaseSettings, DbConnection sqlConnection)
        {
            DbCommand retVal = null;

            if (null == sqlConnection || ConnectionState.Open != sqlConnection.State)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING,
                    $"No open connection to [{databaseSettings.DatabaseName}] on [{databaseSettings.ServerName}], so nothing was read",
                    databaseSettings.Database, GPALObjectType.Database);
            else if (true == string.IsNullOrWhiteSpace(databaseSettings.VerbSQL) && CommandType.StoredProcedure == databaseSettings.SqlCommandType
                && null != databaseSettings.StoredProcedure && false == ProviderFor(databaseSettings).HasStoredProcedures)
                NoStoredProcedures(databaseSettings);
            else
            {
                retVal = BuildReadCommand(databaseSettings, sqlConnection);

                if (null == retVal)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR,
                        "Nothing said what to read. Set one of .WithSQLCommand, .WithReadAs, .WithTableName or .WithStoredProcedure",
                        databaseSettings.Database, GPALObjectType.Database);
            }

            return retVal;
        }

        /// <summary>
        /// Runs the read and returns the first column of the first row, for a count, maximum or status.
        /// </summary>
        /// <param name="databaseSettings">Settings saying what to read.</param>
        /// <param name="value">Receives the value; null when the query returned no rows or a null.</param>
        public static void GetScalar(DatabaseSettings databaseSettings, out string value)
        {
            string retVal = null;

            // Clear LastError and the outputs before opening, so they only describe this call.
            databaseSettings.LastError = null;
            ClearOutputs(databaseSettings);

            DbConnection sqlConnection = OpenConnection(databaseSettings);
            DbCommand cmd = ReadCommandOrNothing(databaseSettings, sqlConnection);

            if (null != cmd)
            {
                try
                {
                    object answer = cmd.ExecuteScalar();

                    retVal = DBNull.Value == answer ? null : answer?.ToString();

                    CollectOutputs(databaseSettings, cmd);
                }
                catch (Exception ex)
                {
                    RecordFailure(databaseSettings, ex, $"Failed reading with [{cmd.CommandText}]", cmd.CommandText, databaseSettings.ParametersGrid, -1);
                }
            }

            // also when nothing was run
            Close(databaseSettings);

            value = retVal;
        }

        /// <summary>
        /// Runs whatever is defined in DatabaseSettings (SqlCommand/ReadSQL/TableName/StoredProcedure) and
        /// fills a DataSet. A query/sproc can return more than one result set, and we don't know in advance
        /// whether it will - so this is the one real execution path; GetGrid/GetDataTable are thin conversions
        /// of whatever comes back from here.
        /// </summary>
        public static int GetDataSet(DatabaseSettings databaseSettings, out DataSet dataSet)
        {
            DataSet returnDataSet = new DataSet();

            // Clear LastError and the outputs before opening, so they only describe this call.
            databaseSettings.LastError = null;
            ClearOutputs(databaseSettings);

            DbConnection sqlConnection = OpenConnection(databaseSettings);
            DbCommand cmd = ReadCommandOrNothing(databaseSettings, sqlConnection);

            if (null != cmd)
            {
                try
                {
                    ProviderFor(databaseSettings).Fill(cmd, returnDataSet);

                    CollectOutputs(databaseSettings, cmd);
                }
                catch (Exception ex)
                {
                    RecordFailure(databaseSettings, ex, $"Failed reading with [{cmd.CommandText}]", cmd.CommandText, databaseSettings.ParametersGrid, -1);
                }
            }

            // also when nothing was run
            Close(databaseSettings);

            dataSet = returnDataSet;
            return dataSet.Tables.Count;
        }
        /// <summary>
        /// A grid is just rows of strings, so unlike DataTable it can hold every result set a query returns -
        /// each table's rows get appended in order, widening/narrowing row length per table as needed.
        /// </summary>
        public static int GetGrid(DatabaseSettings databaseSettings, out IGPALGrid<string> dataGrid)
        {
            IGPALGrid<string> returnDataGrid = GPAL.Grid.ToGPALObject();
            GetDataSet(databaseSettings, out DataSet dataSet);

            var rowCountsPerTable = new List<int>();
            int rowsAdded = 0;

            // the first result set's column names, kept apart from the parameters so the next call sends only what was set
            databaseSettings.ResultColumns = 0 < dataSet.Tables.Count
                ? dataSet.Tables[0].Columns.Cast<DataColumn>().Select(column => column.ColumnName).ToList()
                : new List<string>();

            foreach (DataTable table in dataSet.Tables)
            {
                int rowsAddedForTable = 0;
                foreach (DataRow row in table.Rows)
                {
                    if (0 < databaseSettings.RowCount && rowsAdded >= databaseSettings.RowCount)
                        break;
                    returnDataGrid.AddRow(row.ItemArray.Select(v => v.ToString()).ToList());
                    rowsAdded++;
                    rowsAddedForTable++;
                }
                rowCountsPerTable.Add(rowsAddedForTable);
            }
            databaseSettings.LastGridRowCountsPerTable = rowCountsPerTable;

            dataGrid = returnDataGrid;
            return dataGrid.Count();
        }
        /// <summary>
        /// A DataTable can only hold one result set's schema. If the query returned more than one, everything
        /// past the first is discarded here - use SaveTo(out DataSet) instead if you need all of them.
        /// </summary>
        public static int GetDataTable(DatabaseSettings databaseSettings, out DataTable dataTable)
        {
            GetDataSet(databaseSettings, out DataSet dataSet);

            if (dataSet.Tables.Count > 1)
            {
                GPAL.PublishSimpleEvent(GPALEventType.WARNING,
                    $"Query returned [{dataSet.Tables.Count}] result sets; SaveTo(out DataTable) only keeps the first. Use SaveTo(out DataSet) to get all of them.",
                    databaseSettings.Database, GPALObjectType.Database);
            }

            dataTable = dataSet.Tables.Count > 0 ? dataSet.Tables[0] : new DataTable();
            return dataTable.Rows.Count;
        }
        /// <summary>
        /// Builds an INSERT from the table name and parameter definitions, as a read with only a table name gets a
        /// SELECT. Each parameter becomes a column, in definition order.
        /// </summary>
        /// <param name="databaseSettings">Settings with the table name and parameters.</param>
        /// <returns>The INSERT, or null when the table name or the parameters are missing.</returns>
        internal static string BuildInsertStatement(DatabaseSettings databaseSettings)
        {
            string retVal = null;
            bool hasTable = false == string.IsNullOrWhiteSpace(databaseSettings.TableName);
            bool hasColumns = 0 < databaseSettings.ColumnList.Count;

            // If only one of table name or parameters is set, publish which is missing. If neither is set, the write
            // reports it.
            if (false == hasTable || false == hasColumns)
            {
                if (true == hasTable || true == hasColumns)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR,
                        "An insert needs a table name and at least one parameter to write. Set .WithTableName and one of the parameter calls",
                        databaseSettings.Database, GPALObjectType.Database);
            }
            else
            {
                // joined with ", ", so no separator follows the last column
                string columns = string.Join(", ", databaseSettings.ColumnList.Select(databaseColumn => databaseColumn.ColumnName));
                string parameters = string.Join(", ", databaseSettings.ColumnList.Select(databaseColumn => $"@{databaseColumn.ColumnName}"));

                retVal = $"INSERT INTO {databaseSettings.TableName} ({columns}) VALUES ({parameters})";
            }

            return retVal;
        }

        /// <summary>
        /// Builds an UPDATE or DELETE from the table name, the parameter definitions and the key columns. An update sets
        /// every parameter that is not a key column; both match rows on every key column.
        /// </summary>
        /// <param name="databaseSettings">Settings with the table name, parameters and key columns.</param>
        /// <returns>The statement, or null when the table name, the parameters or the key columns are missing.</returns>
        internal static string BuildKeyedStatement(DatabaseSettings databaseSettings)
        {
            string retVal = null;
            bool isUpdate = DatabaseSettings.CrudVerb.Update == databaseSettings.Verb;
            string verb = true == isUpdate ? "UPDATE" : "DELETE";
            bool hasTable = false == string.IsNullOrWhiteSpace(databaseSettings.TableName);
            bool hasColumns = 0 < databaseSettings.ColumnList.Count;
            bool hasKeys = 0 < databaseSettings.KeyColumns.Count;

            // each key column as the parameter it names, null when no parameter has that name
            List<DatabaseSettings.DatabaseColumn> keys = databaseSettings.KeyColumns
                .Select(key => databaseSettings.ColumnList.FirstOrDefault(column => string.Equals(column.ColumnName, key, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            List<string> notParameters = databaseSettings.KeyColumns.Where((key, index) => null == keys[index]).ToList();

            // If only some of table name, parameters and key columns are set, publish what is needed. If none is set,
            // the write reports it.
            if (false == hasTable || false == hasColumns || false == hasKeys)
            {
                if (true == hasTable || true == hasColumns || true == hasKeys)
                    GPAL.PublishSimpleEvent(GPALEventType.ERROR,
                        $"[{verb}] needs a table name, its parameters and the key column it matches rows on. Set .WithTableName, the parameter calls and .WithKeyColumn",
                        databaseSettings.Database, GPALObjectType.Database);
            }
            else if (0 < notParameters.Count)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR,
                    $"Key column [{string.Join(", ", notParameters)}] is not one of the parameters, so no [{verb}] was built. Define it with one of the parameter calls",
                    databaseSettings.Database, GPALObjectType.Database);
            else
            {
                string where = string.Join(" AND ", keys.Select(key => $"{key.ColumnName} = @{key.ColumnName}"));

                if (false == isUpdate)
                    retVal = $"DELETE FROM {databaseSettings.TableName} WHERE {where}";
                else
                {
                    List<string> sets = databaseSettings.ColumnList
                        .Where(column => false == keys.Contains(column))
                        .Select(column => $"{column.ColumnName} = @{column.ColumnName}")
                        .ToList();

                    if (0 == sets.Count)
                        GPAL.PublishSimpleEvent(GPALEventType.ERROR,
                            "Every parameter is a key column, so the update has nothing to set and was not built. Define the columns to set with the parameter calls",
                            databaseSettings.Database, GPALObjectType.Database);
                    else
                        retVal = $"UPDATE {databaseSettings.TableName} SET {string.Join(", ", sets)} WHERE {where}";
                }
            }

            return retVal;
        }

        /// <summary>
        /// Returns the statement a write runs, from the first of: the verb's sql, SqlCommand/StoredProcedure, or the
        /// table name. From the table name, .Create builds an insert, and .Update and .Delete build a statement that
        /// matches rows on the key columns WithKeyColumn named.
        /// </summary>
        /// <param name="databaseSettings">Settings saying what to write.</param>
        /// <returns>The statement to run; null when nothing says what to run.</returns>
        internal static string BuildWriteStatement(DatabaseSettings databaseSettings)
        {
            string retVal = false == string.IsNullOrWhiteSpace(databaseSettings.VerbSQL)
                ? databaseSettings.VerbSQL
                : databaseSettings.SqlCommand;

            if (string.IsNullOrWhiteSpace(retVal) && DatabaseSettings.CrudVerb.Create == databaseSettings.Verb)
                retVal = BuildInsertStatement(databaseSettings);
            else if (string.IsNullOrWhiteSpace(retVal)
                && (DatabaseSettings.CrudVerb.Update == databaseSettings.Verb || DatabaseSettings.CrudVerb.Delete == databaseSettings.Verb))
                retVal = BuildKeyedStatement(databaseSettings);

            return retVal;
        }
        /// <summary>
        /// Execute SQL passing in parameters
        /// When ColumnList has a Structured column, parameterTokens is the one table-valued parameter
        /// </summary>
        /// <param name="databaseSettings"></param>
        /// <param name="sqlToRun"></param>
        /// <param name="parameterTokens"></param>
        /// <returns></returns>
        internal static int ExecuteSQL(DatabaseSettings databaseSettings, string sqlToRun, IGPALGrid<string> parameterTokens = null)
        {
            return ExecuteSQL(databaseSettings, sqlToRun, parameterTokens, out _);
        }
        /// <summary>Same execution as the other overload, but also reports the affected-row count of each
        /// individual statement in the batch (via SqlCommand.StatementCompleted), not just the aggregate total.</summary>
        internal static int ExecuteSQL(DatabaseSettings databaseSettings, string sqlToRun, IGPALGrid<string> parameterTokens, out List<int> rowCountsPerStatement)
        {
            // Clear LastError and the outputs before opening, so they only describe this call.
            databaseSettings.LastError = null;
            ClearOutputs(databaseSettings);

            // Use SqlCommandType only when running SqlCommand itself. A statement from the verb's sql or the table name
            // is Text, so a leftover stored procedure type does not apply.
            CommandType commandType = sqlToRun == databaseSettings.SqlCommand
                ? databaseSettings.SqlCommandType
                : CommandType.Text;

            // OpenConnection hands back the open connection, or opens one if it is missing or was left closed
            DbConnection connection = OpenConnection(databaseSettings);
            DatabaseProvider provider = ProviderFor(databaseSettings);

            int rowCount = 0;
            int rowBeingWritten = -1;
            bool ranPerRow = false;
            var statementCounts = new List<int>();
            var structuredColumn = databaseSettings.ColumnList.FirstOrDefault(c => c.ColumnType == SqlDbType.Structured);

            // No open connection or no sql: publish the reason instead of the provider's error.
            if (null == connection || ConnectionState.Open != connection.State)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING,
                    $"No open connection to [{databaseSettings.DatabaseName}] on [{databaseSettings.ServerName}], so nothing was run",
                    databaseSettings.Database, GPALObjectType.Database);
            else if (string.IsNullOrWhiteSpace(sqlToRun))
                GPAL.PublishSimpleEvent(GPALEventType.ERROR,
                    "Nothing said what to run. Set one of .WithSQLCommand, .WithCreateAs, .WithUpdateAs, .WithDeleteAs or .WithStoredProcedure, or give .Create a .WithTableName and its parameters to write, and .Update and .Delete those and a .WithKeyColumn",
                    databaseSettings.Database, GPALObjectType.Database);
            else if (null != parameterTokens && 0 == parameterTokens.Rows)
                GPAL.PublishSimpleEvent(GPALEventType.WARNING,
                    "The parameter grid has no rows, so nothing was run",
                    databaseSettings.Database, GPALObjectType.Database);
            else if (CommandType.StoredProcedure == commandType && false == provider.HasStoredProcedures)
                NoStoredProcedures(databaseSettings);
            else if (null != parameterTokens && null != structuredColumn && false == provider.HasTableParameters)
                GPAL.PublishSimpleEvent(GPALEventType.ERROR,
                    $"[{databaseSettings.DatabaseType}] takes no table parameters, so [@{structuredColumn.ColumnName}] was not sent and nothing was run. Leave out .WithTableParameter to run once per row",
                    databaseSettings.Database, GPALObjectType.Database);
            else
            {
                using DbCommand sqlCommand = NewCommand(connection, sqlToRun, commandType);

                PrepareCommand(databaseSettings, sqlCommand);

                // a provider that cannot count each statement gets each run's total instead
                bool countsItself = provider.CountStatements(sqlCommand, statementCounts);

                CheckReturnValue(databaseSettings, commandType, provider);

                try
                {
                    if (parameterTokens != null && parameterTokens.Rows > 0)
                    {
                        if (structuredColumn != null)
                        {
                            if (string.IsNullOrEmpty(structuredColumn.TvTableTypeName))
                                throw new InvalidOperationException($"UDTT Type Name required for Table Value column @[{structuredColumn.ColumnName}]. Use .WithUDTTName()");

                            var dataTable = new DataTable();
                            int columnCount = parameterTokens.Columns;

                            for (int i = 0; i < columnCount; i++)
                            {
                                dataTable.Columns.Add($"Column{i}", typeof(string));
                            }

                            foreach (var row in parameterTokens)
                            {
                                if (row.Count != columnCount)
                                {
                                    GPAL.PublishSimpleEvent(GPALEventType.WARNING,
                                        $"Row [{row}] has [{row.Count}] values, but expected [{columnCount}]. Skipping row.",
                                        parameterTokens, GPALObjectType.Other);
                                    continue;
                                }
                                dataTable.Rows.Add(row.ToArray());
                            }

                            // only SQL Server takes a table parameter, so the command is SQL Server's
                            var param = ((SqlCommand)sqlCommand).Parameters.AddWithValue($"@{structuredColumn.ColumnName}", dataTable);
                            param.SqlDbType = SqlDbType.Structured;
                            param.TypeName = structuredColumn.TvTableTypeName;

                            // the outputs go with the table, each with no value
                            foreach (DatabaseSettings.DatabaseColumn outputColumn in databaseSettings.ColumnList.Where(column => null != column.Output))
                                AddParameter(sqlCommand, outputColumn, null, provider);
                        }
                        else
                        {
                            // Run the command once per grid row. Parameters added one at a time are one row.
                            foreach (var parameters in parameterTokens)
                            {
                                rowBeingWritten++;
                                sqlCommand.Parameters.Clear();

                                AddRowParameters(databaseSettings, sqlCommand, parameters, provider);

                                AddReturnValue(databaseSettings, sqlCommand, provider);

                                int rowsThisRun = sqlCommand.ExecuteNonQuery();

                                CollectOutputs(databaseSettings, sqlCommand);

                                rowCount += rowsThisRun;

                                if (false == countsItself)
                                    statementCounts.Add(rowsThisRun);
                            }

                            ranPerRow = true;
                        }
                    }

                    // Run once for the table-valued path (whole grid in one command) and for a command with no
                    // parameters.
                    if (false == ranPerRow)
                    {
                        AddReturnValue(databaseSettings, sqlCommand, provider);

                        rowCount = sqlCommand.ExecuteNonQuery();

                        CollectOutputs(databaseSettings, sqlCommand);

                        if (false == countsItself)
                            statementCounts.Add(rowCount);
                    }
                }
                catch (Exception ex)
                {
  
                    RecordFailure(databaseSettings, ex, $"Failed running [{sqlToRun}]", sqlToRun, parameterTokens, rowBeingWritten);
                }
            }

            // also when nothing was run; left open while a transaction is
            Close(databaseSettings);

            rowCountsPerStatement = statementCounts;
            return rowCount;
        }
        /// <summary>
        /// Records the database error, publishes it and runs the failure callback. Every failure path calls this.
        /// </summary>
        /// <param name="databaseSettings">Settings whose database holds the error</param>
        /// <param name="ex">The exception thrown</param>
        /// <param name="message">What was being attempted, without the exception text</param>
        /// <param name="sql">The sql that was running; null when there was none yet</param>
        /// <param name="parameterTokens">The rows it was running against; null when there were none</param>
        /// <param name="row">The row being written; -1 when the failure was not on a row</param>
        internal static void RecordFailure(DatabaseSettings databaseSettings, Exception ex, string message, string sql, IGPALGrid<string> parameterTokens, int row)
        {
            databaseSettings.LastError = new GPALDatabase.DatabaseError
            {
                Number = ProviderFor(databaseSettings)?.ErrorNumber(ex) ?? 0,
                Message = ex.Message,
                Sql = sql,
                Parameters = parameterTokens,
                Row = row,
                RowValues = 0 <= row && row < (parameterTokens?.Rows ?? 0) ? new List<string>(parameterTokens[row]) : null,
                Occurred = DateTime.Now,
                Exception = ex
            };

            // An error from the database is published as ERROR, anything else as EXCEPTION. Passing the exception
            // fires the exception handler, and the publish takes the screenshot.
            GPAL.PublishSimpleEvent(ex is DbException ? GPALEventType.ERROR : GPALEventType.EXCEPTION,
                message, databaseSettings.Database, GPALObjectType.Database, ex);

            CallOnErrorHandler(databaseSettings);
        }

        private static void CallOnErrorHandler(DatabaseSettings databaseSettings)
        {
            // A failure inside the callback is recorded but does not call it again, which would repeat until the stack
            // overflows when the failure persists.
            if (null != databaseSettings.CallOnErrorHandler && null == databaseSettings.ErrorCallbackSince)
            {
                databaseSettings.ErrorCallbackSince = DateTime.Now;

                try
                {
                    databaseSettings.CallOnErrorHandler(databaseSettings.Database);
                }
                finally
                {
                    databaseSettings.ErrorCallbackSince = null;
                }
            }

            RollBack(databaseSettings, true);

            // Open() keeps the connection, so one failed statement does not end the session
            if (null == databaseSettings.OpenedAt && null != databaseSettings.Connection && ConnectionState.Open == databaseSettings.Connection.State)
            {
                databaseSettings.Connection.Close();
                databaseSettings.Connection = null;
            }
        }
        static SqlDbType GetSqlDbTypeFromName(string dataTypeName)
        {
            switch (dataTypeName.ToLower())
            {
                case "char":
                    return SqlDbType.Char;
                case "nchar":
                    return SqlDbType.NChar;
                case "ntext":
                    return SqlDbType.NText;
                case "nvarchar":
                    return SqlDbType.NVarChar;
                case "text":
                    return SqlDbType.Text;
                case "varchar":
                    return SqlDbType.VarChar;
                case "xml":
                    return SqlDbType.Xml;
                case "date":
                    return SqlDbType.Date;
                case "datetime":
                    return SqlDbType.DateTime;
                case "datetime2":
                    return SqlDbType.DateTime2;
                case "smalldatetime":
                    return SqlDbType.SmallDateTime;
                case "time":
                    return SqlDbType.Time;
                case "timestamp":
                    return SqlDbType.Timestamp;
                case "decimal":
                    return SqlDbType.Decimal;
                case "money":
                    return SqlDbType.Money;
                case "smallmoney":
                    return SqlDbType.SmallMoney;
                case "float":
                    return SqlDbType.Float;
                case "real":
                    return SqlDbType.Real;
                case "image":
                    return SqlDbType.Image;
                case "bit":
                    return SqlDbType.Bit;
                case "int":
                    return SqlDbType.Int;
                case "smallint":
                    return SqlDbType.SmallInt;
                // Add cases for other types as needed
                default:
                    throw new ArgumentException("Unknown SqlDbType: " + dataTypeName);
            }
        }
        /// <summary>
        /// DataTable columns (filled via SqlDataAdapter) only carry the CLR type, not the SQL Server native
        /// type name that GetSqlDbTypeFromName expects - so a separate mapping is needed here.
        /// </summary>
        static SqlDbType GetSqlDbTypeFromClrType(Type clrType)
        {
            switch (Type.GetTypeCode(clrType))
            {
                case TypeCode.String: return SqlDbType.NVarChar;
                case TypeCode.Boolean: return SqlDbType.Bit;
                case TypeCode.Byte: return SqlDbType.TinyInt;
                case TypeCode.Int16: return SqlDbType.SmallInt;
                case TypeCode.Int32: return SqlDbType.Int;
                case TypeCode.Int64: return SqlDbType.BigInt;
                case TypeCode.Single: return SqlDbType.Real;
                case TypeCode.Double: return SqlDbType.Float;
                case TypeCode.Decimal: return SqlDbType.Decimal;
                case TypeCode.DateTime: return SqlDbType.DateTime;
                default:
                    if (clrType == typeof(Guid)) return SqlDbType.UniqueIdentifier;
                    if (clrType == typeof(byte[])) return SqlDbType.VarBinary;
                    if (clrType == typeof(TimeSpan)) return SqlDbType.Time;
                    if (clrType == typeof(DateTimeOffset)) return SqlDbType.DateTimeOffset;
                    return SqlDbType.NVarChar;
            }
        }
        private static object ReturnParameterOfType(string parmValue, SqlDbType sqlDbType)
        {
            if (string.IsNullOrEmpty(parmValue))
            {
                GPAL.PublishSimpleEvent(GPALEventType.WARNING,
                    $"Parameter value is null or empty for SqlDbType [{sqlDbType}]. Returning DBNull.Value.",
                    null, GPALObjectType.Other);
                return DBNull.Value;
            }

            try
            {
                switch (sqlDbType)
                {
                    case SqlDbType.Char:
                    case SqlDbType.NChar:
                    case SqlDbType.NText:
                    case SqlDbType.NVarChar:
                    case SqlDbType.Text:
                    case SqlDbType.VarChar:
                    case SqlDbType.Xml:
                        return parmValue;

                    case SqlDbType.Date:
                    case SqlDbType.DateTime:
                    case SqlDbType.DateTime2:
                    case SqlDbType.SmallDateTime:
                        return DateTime.TryParse(parmValue, out DateTime dateResult) ? (object)dateResult : DBNull.Value;

                    // A SQL Server time column is a TimeSpan and rejects a DateTime. Keep only the time of day:
                    // "14:30:00" and "2026-09-03 14:30:00" both write 14:30.
                    case SqlDbType.Time:
                        if (TimeSpan.TryParse(parmValue, out TimeSpan timeResult))
                            return timeResult;

                        return DateTime.TryParse(parmValue, out DateTime timeOfDayResult) ? (object)timeOfDayResult.TimeOfDay : DBNull.Value;

                    case SqlDbType.DateTimeOffset:
                        return DateTimeOffset.TryParse(parmValue, out DateTimeOffset offsetResult) ? (object)offsetResult : DBNull.Value;

                    case SqlDbType.Decimal:
                    case SqlDbType.Money:
                    case SqlDbType.SmallMoney:
                        return Decimal.TryParse(parmValue, out decimal decimalResult) ? (object)decimalResult : DBNull.Value;

                    // SQL Server float is a Double (real is a Single); read it as Double.
                    case SqlDbType.Float:
                        return double.TryParse(parmValue, out double doubleResult) ? (object)doubleResult : DBNull.Value;

                    case SqlDbType.Real:
                        return float.TryParse(parmValue, out float floatResult) ? (object)floatResult : DBNull.Value;

                    case SqlDbType.Bit:
                        return bool.TryParse(parmValue, out bool boolResult) ? (object)boolResult : (int.TryParse(parmValue, out int intBitResult) ? (object)(intBitResult != 0) : DBNull.Value);

                    case SqlDbType.Int:
                    case SqlDbType.SmallInt:
                        return int.TryParse(parmValue, out int intResult) ? (object)intResult : DBNull.Value;

                    case SqlDbType.BigInt:
                        return long.TryParse(parmValue, out long longResult) ? (object)longResult : DBNull.Value;

                    case SqlDbType.UniqueIdentifier:
                        return Guid.TryParse(parmValue, out Guid guidResult) ? (object)guidResult : DBNull.Value;

                    case SqlDbType.Image:
                    case SqlDbType.VarBinary:
                    case SqlDbType.Binary:
                        try
                        {
                            return Convert.FromBase64String(parmValue);
                        }
                        catch (FormatException ex)
                        {
                            GPAL.PublishSimpleEvent(GPALEventType.WARNING,
                                $"Failed to decode Base64 string [{parmValue}] for SqlDbType [{sqlDbType}]. Returning DBNull.Value.",
                                null, GPALObjectType.Other, ex);
                            return DBNull.Value;
                        }

                    case SqlDbType.Timestamp:
                        try
                        {
                            if (ulong.TryParse(parmValue, out ulong ulongResult))
                            {
                                return BitConverter.GetBytes(ulongResult).Reverse().ToArray();
                            }
                            throw new FormatException("Invalid numeric string for Timestamp");
                        }
                        catch (Exception ex)
                        {
                            GPAL.PublishSimpleEvent(GPALEventType.WARNING,
                                $"Failed to parse [{parmValue}] as Timestamp. Returning DBNull.Value.",
                                null, GPALObjectType.Other, ex);
                            return DBNull.Value;
                        }

                    case SqlDbType.Variant:
                        if (int.TryParse(parmValue, out int variantIntResult))
                            return variantIntResult;
                        if (decimal.TryParse(parmValue, out decimal variantDecResult))
                            return variantDecResult;
                        if (DateTime.TryParse(parmValue, out DateTime variantDateResult))
                            return variantDateResult;
                        if (Guid.TryParse(parmValue, out Guid variantGuidResult))
                            return variantGuidResult;
                        return parmValue;

                    case SqlDbType.Structured:
                        GPAL.PublishSimpleEvent(GPALEventType.WARNING,
                            $"SqlDbType.Structured is not supported for individual parameter values. Use a multi-row GPALGrid<string> in ExecuteSQL. Returning DBNull.Value.",
                            null, GPALObjectType.Other);
                        return DBNull.Value;

                    default:
                        GPAL.PublishSimpleEvent(GPALEventType.WARNING,
                            $"Unsupported SqlDbType [{sqlDbType}] for parameter value [{parmValue}]. Returning DBNull.Value.",
                            null, GPALObjectType.Other);
                        return DBNull.Value;
                }
            }
            catch (Exception ex)
            {
                GPAL.PublishSimpleEvent(GPALEventType.WARNING,
                    $"Failed to convert parameter value [{parmValue}] to SqlDbType [{sqlDbType}]. Returning DBNull.Value.",
                    null, GPALObjectType.Other, ex);
                return DBNull.Value;
            }
        }
        /// <summary>
        /// Run whatever is defined in the Database object, return the result set and tokenize it into rows/cols grid
        /// </summary>
        /// <param name="currentUOW">The unit of work the input database is attached to, when there is one</param>
        /// <param name="inputDatabase">The GPAL Database definition</param>
        internal static void TokenizeDatabase(UnitOfWork currentUOW, IGPALDatabase inputDatabase)
        {
            IGPALGrid<string> tokens;
            if (null != currentUOW)
                currentUOW.InputDatabase = inputDatabase;
            int rowCount = DatabaseHelper.GetGrid(((GPALDatabase)inputDatabase).DatabaseSettings, out tokens);
            ((GPALDatabase)inputDatabase).Tokens = tokens;
            ((GPALDatabase)inputDatabase).DatabaseSettings.ParametersUsedAt = DateTime.Now;   // the read ran with the parameters
        }
        /// <summary>
        /// Converts a DataTable into string rows for the parameterized paths, and returns its column names and types.
        /// </summary>
        /// <param name="dataTable">The table to read.</param>
        /// <param name="columnsList">Receives one entry per column.</param>
        /// <returns>The rows; empty when the table is null or has no rows.</returns>
        public static IGPALGrid<string> DataTableToGrid(DataTable dataTable, out List<DatabaseSettings.DatabaseColumn> columnsList)
        {
            IGPALGrid<string> retVal = GPAL.Grid.ToGPALObject();

            columnsList = new List<DatabaseSettings.DatabaseColumn>();

            if (null != dataTable)
            {
                foreach (DataColumn column in dataTable.Columns)
                    columnsList.Add(new DatabaseSettings.DatabaseColumn(column.ColumnName, GetSqlDbTypeFromClrType(column.DataType)));

                foreach (DataRow row in dataTable.Rows)
                    retVal.AddRow(row.ItemArray.Select(value => DBNull.Value == value ? null : value?.ToString()).ToList());
            }

            return retVal;
        }
        public static void TokenizeDatabase(GPALDatabase inputDatabase)
        {
            IGPALGrid<string> tokens;
            int rowCount = DatabaseHelper.GetGrid(inputDatabase.DatabaseSettings, out tokens);
            inputDatabase.Tokens = tokens;
            inputDatabase.DatabaseSettings.ParametersUsedAt = DateTime.Now;   // the read ran with the parameters
        }
    }

    /// <summary>
    /// DataTable extension method
    /// set the order of the columns in a datatable based upon the order of strings in an array
    /// </summary>
    public static class DataTableExtensions
    {
        public static void SetColumnsOrder(this DataTable table, params String[] columnNames)
        {
            int columnIndex = 0;
            foreach (var columnName in columnNames)
            {
                if (table.Columns.Contains(columnName))
                {
                    table.Columns[columnName].SetOrdinal(columnIndex);
                    columnIndex++;
                }
            }
        }
    }
}

