using System;
using System.Data;
using System.Data.SqlClient;
using PromoDesk.Domain;
using PromoDesk.Interfaces;

namespace PromoDesk.DAL
{
    public sealed class SqlStore : IStore
    {
        private readonly string connectionString;

        public SqlStore(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new ArgumentException("Не задана строка подключения к SQL Server.");
            this.connectionString = connectionString;
        }

        public Snapshot Read()
        {
            return Execute(null);
        }

        public void Write(Action<IWork> change)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            Execute(change);
        }

        private Snapshot Execute(Action<IWork> change)
        {
            try
            {
                using (var connection = new SqlConnection(connectionString))
                {
                    connection.Open();
                    using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
                    {
                        LockSnapshot(connection, transaction, change != null);
                        Snapshot data = SnapshotReader.Load(connection, transaction);
                        if (change != null) change(new SqlWork(connection, transaction, data));
                        transaction.Commit();
                        return data;
                    }
                }
            }
            catch (SqlException ex)
            {
                throw new InvalidOperationException(ErrorText(ex.Number), ex);
            }
        }

        private static void LockSnapshot(SqlConnection connection, SqlTransaction transaction, bool writing)
        {
            const string sql = @"
DECLARE @result int;
EXEC @result = sys.sp_getapplock
    @Resource = N'PromoDeskCourse.Work',
    @LockMode = @mode, @LockOwner = 'Transaction', @LockTimeout = 8000;
SELECT @result;";
            using (var cmd = new SqlCommand(sql, connection, transaction))
            {
                cmd.Parameters.Add("@mode", SqlDbType.NVarChar, 32).Value = writing ? "Exclusive" : "Shared";
                if ((int)cmd.ExecuteScalar() < 0)
                    throw new InvalidOperationException("База занята другой операцией. Обновите данные и повторите попытку.");
            }
        }

        private static string ErrorText(int code)
        {
            switch (code)
            {
                case 2601:
                case 2627:
                    return "Запись уже существует. Проверьте номер заказа, участника и номера подтверждений.";
                case 547:
                    return "Нарушено ограничение базы данных. Проверьте статус, подтверждения и суммы.";
                case 8152:
                case 2628:
                case 8115:
                    return "Одно из значений слишком длинное или сумма превышает допустимый предел.";
                case 207:
                case 208:
                case 4060:
                    return "База данных недоступна или схема не совпадает. Проверьте сервер, права и выполнение Database/Setup.sql.";
                case 1205:
                case 1222:
                case -2:
                    return "Не удалось завершить операцию вовремя. Обновите список и проверьте статус заявки.";
                default:
                    return "Ошибка SQL Server (" + code + "). Проверьте соединение, доступ к базе и историю операций перед повтором.";
            }
        }
    }
}
