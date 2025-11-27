using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace PluginRest
{
    public class VerificaPedidoAberto : IPlugin
    {
        private const string ENTIDADE_PEDIDO = "rs_pedido";
        private const string NOME_CAMPO_CLIENTE = "rs_clientes";
        private const string NOME_CAMPO_STATUS = "rs_status";
        private const int VALOR_STATUS_ABERTO = 126250000;

        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity target && target.LogicalName == ENTIDADE_PEDIDO)
            {

                if (context.PrimaryEntityName != ENTIDADE_PEDIDO || context.MessageName.ToUpper() != "CREATE")
                {
                    return;
                }

                if (target.Contains(NOME_CAMPO_CLIENTE) && target[NOME_CAMPO_CLIENTE] is EntityReference)
                {
                    EntityReference clienteRef = (EntityReference)target[NOME_CAMPO_CLIENTE];

                    Guid clienteId = clienteRef.Id;
                    tracingService.Trace($"Iniciando validação para Cliente ID: {clienteId}");

                    // Consulta para Pedidos Abertos

                    QueryExpression query = new QueryExpression(ENTIDADE_PEDIDO);
                    query.ColumnSet = new ColumnSet(false);
                    query.Criteria.AddCondition(NOME_CAMPO_CLIENTE, ConditionOperator.Equal, clienteId);
                    query.Criteria.AddCondition(NOME_CAMPO_STATUS, ConditionOperator.Equal, VALOR_STATUS_ABERTO);
                    query.TopCount = 1;

                    EntityCollection pedidosAbertos = service.RetrieveMultiple(query);

                    // Validação e Bloqueio
                    if (pedidosAbertos.Entities.Count > 0)
                    {
                        tracingService.Trace($"ACHOU: {pedidosAbertos.Entities.Count} pedido aberto encontrado para este cliente.");

                        // Exibe a mensagem ao usuário
                        throw new InvalidPluginExecutionException(
                            OperationStatus.Canceled,
                            $"O cliente já possui um pedido em aberto. Não é possível criar um novo pedido."
                        );
                    }

                    tracingService.Trace("Nenhum pedido aberto encontrado. Criação permitida.");
                }
                else
                {
                    tracingService.Trace($"O campo '{NOME_CAMPO_CLIENTE}' não contém dados ou não é EntityReference. Pulando validação.");
                }
            }
        }
    }
}
