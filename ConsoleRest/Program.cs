using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Tooling.Connector;
using System;

namespace ConsoleRest
{
    class Program
    {

        protected static IOrganizationService provider;

        public static IOrganizationService Provider
        {
            get
            {
                if (provider == null)
                {
                    string connectionString = "stringconnection";


                    CrmServiceClient svc = new CrmServiceClient(connectionString);
                    Console.WriteLine(svc.LastCrmError);

                    if (svc != null && svc.IsReady)
                        provider = svc.OrganizationServiceProxy ?? (IOrganizationService)svc;
                }
                return provider;
            }
            set { provider = value; }
        }

        static void Main(string[] args)
        {

            Console.WriteLine("Olá, criando conexão!");
        }
    }
}