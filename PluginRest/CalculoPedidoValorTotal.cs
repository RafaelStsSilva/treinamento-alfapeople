using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Linq;
using System.ServiceModel;

namespace PluginRest
{
    public class CalculoPedidoValorTotal : IPlugin
    {
        private const string ENTIDADE_ITEM_PEDIDO = "rs_itenspedido";
        private const string ENTIDADE_PEDIDO = "rs_pedido";
        private const string CAMPO_SUBTOTAL_ITEM = "rs_subtotal";
        private const string CAMPO_TOTAL_PEDIDO = "rs_valortotal";
        private const string CAMPO_LOOKUP_PEDIDO = "rs_pedido";
        private const string CAMPO_LOOKUP_CLIENTE = "rs_clientes";
        private const string CAMPO_DESCONTO = "rs_desconto";
        private const string CAMPO_DATANASC = "rs_datanascimento";
        private const int DESCONTO_ANIVERSARIO_PADRAO = 10;

        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            try
            {
                if (context.PrimaryEntityName == ENTIDADE_ITEM_PEDIDO)
                {
                    ExecutarLogicaItemPedido(service, context, tracingService);
                }
                else if (context.PrimaryEntityName == ENTIDADE_PEDIDO && context.MessageName.ToUpper() == "UPDATE")
                {
                    ExecutarLogicaDescontoDireto(service, context, tracingService);
                }
            }
            catch (FaultException<OrganizationServiceFault> ex)
            {
                tracingService.Trace($"Erro na execução do plugin: {ex.Message}");
                throw new InvalidPluginExecutionException($"Erro no processamento do pedido: {ex.Message}", ex);
            }
            catch (Exception ex)
            {
                tracingService.Trace($"Erro inesperado: {ex.ToString()}");
                throw new InvalidPluginExecutionException(ex.Message);
            }
        }

        private void ExecutarLogicaItemPedido(IOrganizationService service, IPluginExecutionContext context, ITracingService tracingService)
        {
            EntityReference pedidoRef = null;

            if (context.MessageName.ToUpper() == "CREATE" || context.MessageName.ToUpper() == "UPDATE")
            {
                Entity itemPedido = (Entity)context.InputParameters["Target"];
                if (itemPedido.Contains(CAMPO_LOOKUP_PEDIDO))
                    pedidoRef = itemPedido.GetAttributeValue<EntityReference>(CAMPO_LOOKUP_PEDIDO);
                else if (context.PostEntityImages.Contains("PostImage") && context.PostEntityImages["PostImage"].Contains(CAMPO_LOOKUP_PEDIDO))
                    pedidoRef = context.PostEntityImages["PostImage"].GetAttributeValue<EntityReference>(CAMPO_LOOKUP_PEDIDO);
            }
            else if (context.MessageName.ToUpper() == "DELETE")
            {
                if (context.PreEntityImages.Contains("PreImage") && context.PreEntityImages["PreImage"].Contains(CAMPO_LOOKUP_PEDIDO))
                    pedidoRef = context.PreEntityImages["PreImage"].GetAttributeValue<EntityReference>(CAMPO_LOOKUP_PEDIDO);
            }

            if (pedidoRef == null || pedidoRef.LogicalName != ENTIDADE_PEDIDO) return;

            Guid pedidoId = pedidoRef.Id;
            tracingService.Trace($"[ItemPedido] Pedido ID para recálculo: {pedidoId}");

            decimal totalCalculado = RecalcularSomaItens(service, pedidoId, tracingService);
            AplicarDescontoEAtualizar(service, pedidoId, totalCalculado, tracingService);
        }

        private void ExecutarLogicaDescontoDireto(IOrganizationService service, IPluginExecutionContext context, ITracingService tracingService)
        {
            Guid pedidoId = context.PrimaryEntityId;
            tracingService.Trace($"[PedidoDireto] Pedido ID para recálculo de desconto: {pedidoId}");

            Entity pedidoExistente = service.Retrieve(ENTIDADE_PEDIDO, pedidoId, new ColumnSet(CAMPO_TOTAL_PEDIDO));

            if (!pedidoExistente.Contains(CAMPO_TOTAL_PEDIDO))
            {
                tracingService.Trace("Campo de valor total não encontrado no registro existente. Recálculo cancelado.");
                return;
            }

            decimal totalAtual = pedidoExistente.GetAttributeValue<Money>(CAMPO_TOTAL_PEDIDO).Value;

            AplicarDescontoEAtualizar(service, pedidoId, totalAtual, tracingService);
        }

        private decimal RecalcularSomaItens(IOrganizationService service, Guid pedidoId, ITracingService tracingService)
        {
            string fetchXml = $@"
            <fetch aggregate='true'>
                <entity name='{ENTIDADE_ITEM_PEDIDO}'>
                    <attribute name='{CAMPO_SUBTOTAL_ITEM}' aggregate='sum' alias='total_sum' />
                    <filter type='and'>
                        <condition attribute='{CAMPO_LOOKUP_PEDIDO}' operator='eq' value='{pedidoId}' />
                    </filter>
                </entity>
            </fetch>";

            EntityCollection result = service.RetrieveMultiple(new FetchExpression(fetchXml));
            decimal totalCalculado = 0;

            Entity aggregateResult = result.Entities.FirstOrDefault();
            if (aggregateResult != null && aggregateResult.Contains("total_sum"))
            {
                AliasedValue aliasedTotal = (AliasedValue)aggregateResult["total_sum"];
                totalCalculado = Convert.ToDecimal(aliasedTotal.Value);
            }

            return totalCalculado;
        }

        private void AplicarDescontoEAtualizar(IOrganizationService service, Guid pedidoId, decimal totalBase, ITracingService tracingService)
        {
            int descontoAPlicar = 0;
            decimal totalComDesconto = totalBase;

            Entity pedidoCompleto = service.Retrieve(ENTIDADE_PEDIDO, pedidoId, new ColumnSet(CAMPO_LOOKUP_CLIENTE, CAMPO_DESCONTO));

            Entity pedidoUpdateDesconto = new Entity(ENTIDADE_PEDIDO, pedidoId);
            bool descontoChanged = false;

            if (pedidoCompleto.Contains(CAMPO_LOOKUP_CLIENTE) && pedidoCompleto.GetAttributeValue<EntityReference>(CAMPO_LOOKUP_CLIENTE) is EntityReference clienteRefAniv)
            {
                Entity cliente = service.Retrieve(clienteRefAniv.LogicalName, clienteRefAniv.Id, new ColumnSet(CAMPO_DATANASC));

                if (cliente.Contains(CAMPO_DATANASC) && cliente.Attributes[CAMPO_DATANASC] is DateTime dataNascimento)
                {
                    DateTime hojeUTC = DateTime.UtcNow;
                    string dataAniversario = dataNascimento.ToString("MM-dd");
                    string hoje = hojeUTC.ToString("MM-dd");

                    bool aniversario = dataAniversario == hoje;

                    tracingService.Trace($"Comparação de Datas (MM-dd): Cliente ({dataAniversario}) vs Hoje ({hoje}). Aniversário: {aniversario}.");

                    int descontoAtual = pedidoCompleto.Contains(CAMPO_DESCONTO) ? pedidoCompleto.GetAttributeValue<int>(CAMPO_DESCONTO) : 0;

                    if (aniversario)
                    {
                        descontoAPlicar = DESCONTO_ANIVERSARIO_PADRAO;

                        if (descontoAtual != DESCONTO_ANIVERSARIO_PADRAO)
                        {
                            pedidoUpdateDesconto[CAMPO_DESCONTO] = DESCONTO_ANIVERSARIO_PADRAO;
                            descontoChanged = true;
                            tracingService.Trace($"Aniversário CONFIRMADO. Forçando Desconto para {DESCONTO_ANIVERSARIO_PADRAO}%.");
                        }
                    }
                    else
                    {
                        descontoAPlicar = 0;

                        if (descontoAtual != 0)
                        {
                            pedidoUpdateDesconto[CAMPO_DESCONTO] = 0;
                            descontoChanged = true;

                            tracingService.Trace($"Não é aniversário detectado. Forçando Desconto para 0 (Desconto Atual: {descontoAtual}).");
                        }
                    }

                }
            }

            if (descontoChanged)
            {
                service.Update(pedidoUpdateDesconto);
            }

            if (descontoAPlicar > 0 && descontoAPlicar <= 100)
            {
                decimal valorDesconto = totalBase * (descontoAPlicar / 100m);
                totalComDesconto = totalBase - valorDesconto;
                tracingService.Trace($"Desconto de {descontoAPlicar}% aplicado sobre {totalBase}. Final: {totalComDesconto}");
            }

            AtualizarPedido(service, pedidoId, new Money(totalComDesconto));
        }

        private void AtualizarPedido(IOrganizationService service, Guid pedidoId, Money novoTotal)
        {
            Entity pedidoParaAtualizar = new Entity(ENTIDADE_PEDIDO, pedidoId);
            pedidoParaAtualizar[CAMPO_TOTAL_PEDIDO] = novoTotal;
            service.Update(pedidoParaAtualizar);
        }
    }
}