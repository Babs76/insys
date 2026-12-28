/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : Sales
 * CONFIDENTIALITY AND INTELLECTUAL PROPERTY NOTICE
 * This source code and its associated documentation contain confidential and
 * proprietary information belonging to OpenFactor Technology Group or its
 * applicable intellectual property rights holder.
 * This material is provided solely for authorised development, maintenance,
 * operation or evaluation purposes, as applicable. No person may reproduce,
 * modify, distribute, disclose, publish or otherwise use this material except
 * as expressly permitted by an applicable written agreement or licence.
 * No ownership rights or licence to any intellectual property are granted
 * by the inclusion of this notice, except as expressly provided in an
 * applicable written agreement or licence.
 * Third-party software, open-source components and customer-owned materials
 * remain subject to their respective ownership rights and applicable licences
 * or agreements.
 * UNAUTHORISED ACCESS, USE, COPYING OR DISCLOSURE IS PROHIBITED.
 * ============================================================================
 */
using Insys.BuildingBlocks.Infrastructure;
using Insys.BuildingBlocks.Infrastructure.StaticData;
using Insys.Sales.Application;
using Insys.Sales.Infrastructure.Persistence;
using Insys.Sales.Infrastructure.StaticData;
using Microsoft.Extensions.DependencyInjection;

namespace Insys.Sales.Infrastructure;

public static class SalesInfrastructure
{
    public static IServiceCollection AddSalesInfrastructure(this IServiceCollection services)
    {
        const string schema = SalesDbContext.SchemaName;
        services.AddModuleDbContext<SalesDbContext>(schema, "Sales");
        services.AddStaticData<SalesDbContext>(schema, SalesStaticData.Descriptors);
        services.AddModuleHandlers<SalesDbContext>(typeof(CreateOpportunity).Assembly);
        services.AddDomainEventMapper<SalesEventMapper>(schema);
        services.AddScoped<ISalesRepository, SalesRepository>();
        services.AddScoped<ISalesCodes, SalesCodes>();
        services.AddScoped<SalesChecks>();
        return services;
    }
}
