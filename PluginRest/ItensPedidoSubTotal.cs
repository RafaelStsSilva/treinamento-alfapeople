using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace PluginRest
{
    public class ItensPedidoSubTotal : IPlugin
    {

        private const string ENTIDADE_ITENSPEDIDO = "rs_itenspedido";
        private const string CAMPO_QTDE = "rs_quantidade";
        private const string CAMPO_SUBTOTAL = "rs_subtotal";

        private const string CAMPO_LKUP_PRODUTO = "rs_produto";

        private const string ENTIDADE_PRODUTO = "rs_produto";
        private const string CAMPO_PRECO_PRODUTO = "rs_preco";

        public void Execute(IServiceProvider serviceProvider)
        {

            ITracingService tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);


            if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity target && target.LogicalName == ENTIDADE_ITENSPEDIDO)
            {

                tracingService.Trace("Plugin ItensPedido: Início do cálculo do SubTotal.");

                decimal qtde = 0m;
                EntityReference produtoRef = null;

                if (target.Attributes.Contains(CAMPO_QTDE) && target[CAMPO_QTDE] != null)
                {
                    qtde = target.GetAttributeValue<decimal>(CAMPO_QTDE);
                    tracingService.Trace($"TRACE C1: Leitura de QTDE como DECIMAL OK. Valor: {qtde}");
                }

                if (target.Attributes.Contains(CAMPO_LKUP_PRODUTO) && target[CAMPO_LKUP_PRODUTO] != null)
                {
                    produtoRef = target.GetAttributeValue<EntityReference>(CAMPO_LKUP_PRODUTO);
                    tracingService.Trace($"TRACE P1: Produto Ref lido OK.");
                }
                else
                {
                    Entity preImage2 = context.PreEntityImages["PreImage"];
                    preImage2.GetAttributeValue<EntityReference>(CAMPO_LKUP_PRODUTO);
                    tracingService.Trace($"PreImage: Produto Ref lido OK.");
                }

                if (context.PreEntityImages.Contains("PreImage"))
                {
                    Entity preImage = context.PreEntityImages["PreImage"];

                    if (!target.Attributes.Contains(CAMPO_QTDE) && preImage.Attributes.Contains(CAMPO_QTDE) && preImage[CAMPO_QTDE] != null)
                    {
                        qtde = (decimal)preImage.Attributes[CAMPO_QTDE];
                    }

                    if (!target.Attributes.Contains(CAMPO_LKUP_PRODUTO) && preImage.Attributes.Contains(CAMPO_LKUP_PRODUTO) && preImage[CAMPO_LKUP_PRODUTO] != null)
                    {
                        produtoRef = (EntityReference)preImage.Attributes[CAMPO_LKUP_PRODUTO];
                    }
                }

                if (produtoRef != null && qtde > 0)
                {
                    tracingService.Trace($"Qtde: {qtde}. Produto ID: {produtoRef.Id}");

                    try
                    {
                        Entity produto = service.Retrieve(ENTIDADE_PRODUTO, produtoRef.Id, new ColumnSet(CAMPO_PRECO_PRODUTO));

                        if (produto.Attributes.Contains(CAMPO_PRECO_PRODUTO) && produto[CAMPO_PRECO_PRODUTO] != null)
                        {
                            Money precoProduto = (Money)produto.Attributes[CAMPO_PRECO_PRODUTO];

                            decimal subTotal = qtde * precoProduto.Value;

                            target[CAMPO_SUBTOTAL] = subTotal;
                            tracingService.Trace($"TRACE SUCESSO: SubTotal calculado e atribuído: {subTotal}");
                        }
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidPluginExecutionException("Falha no cálculo do SubTotal do Item de Pedido.", ex);
                    }
                }
            }
        }
    }
}
