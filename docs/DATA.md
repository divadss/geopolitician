# Data sources and coverage

| Dataset | Coverage | Status |
| --- | --- | --- |
| Earth countries and territories | 258 Natural Earth ADM0 units | Modern reference geometry |
| Earth subdivisions | 4,596 Natural Earth ADM1 features | Modern reference geometry |
| Earth surface | Global shaded relief plus coarse rivers and lakes | Modern reference geometry |
| National year-2000 statistics | World Bank population, land area and GDP per capita where reported | Historical observations |
| Earth starting values | Three countries, including 14 Czech region records and two national aggregates | Illustrative |
| Earth flags | Czechia, Germany and Norway | Three local assets |
| Earth transport infrastructure | 9 ports, 8 airports, 3 rail sites and 2 canals | Verified reference sites for 2000 |
| Laboratory fixture | Three fictional countries, six regions, two currencies, staple trade, tourism and Lydia service profiles | Isolated test data |
| Civil terminal fixture | Eight fictional ports and airports | Test-only capacity and disruption inputs |
| Event catalog | 60 supplied definitions in schema 2 | Validated input; illustrative probabilities |
| Reference scenarios | 11 supplied examples in schema 1 | Isolated test data |
| Interventions | Six proposed entries in schema 1 | Inactive source data |

The atlas covers modern administrative geometry. Some borders, territory labels, capital locations and shapes differ from January 2000. All units can be inspected on the map. Economic settlements currently cover Czechia and its 14 regions, plus national aggregates for Germany and Norway. These live inputs are illustrative.

- The 1:10m ADM0 and ADM1 inputs come from Natural Earth v5.1.1. Region polygons were cleaned and simplified together, then dissolved by country to produce the outer borders. Seven ADM0 polygons supply units absent from ADM1. Country and subdivision layers share their exterior edges. Czech subdivision identifiers are mapped to the existing ISO codes used by the simulation. Rivers and lakes remain Natural Earth v5.1.2 at 1:110m. [Natural Earth cultural vectors](https://www.naturalearthdata.com/downloads/10m-cultural-vectors/) · [Terms of use](https://www.naturalearthdata.com/about/terms-of-use/)
- Country observations use World Bank indicators SP.POP.TOTL, AG.LND.TOTL.K2 and NY.GDP.MKTP.CD for 2000. GDP per capita is annual GDP divided by the recorded population. Null values indicate an unavailable observation. These figures are retrospective series using World Bank country definitions. [World Development Indicators](https://databank.worldbank.org/source/world-development-indicators)
- Natural Earth Shaded Relief Basic 1:50m v3.2.0 was downsampled and reprojected to Web Mercator for the bundled display image. [Shaded relief](https://www.naturalearthdata.com/downloads/50m-raster-data/50m-shaded-relief/)
- The three Earth flag SVGs are from Flag Icons v7.5.0. [Flag Icons](https://github.com/lipis/flag-icons/tree/v7.5.0) · [License](https://github.com/lipis/flag-icons/blob/v7.5.0/LICENSE)
- The three supplied Czech-language JSON attachments are preserved verbatim in `data/catalogs` and `data/fixtures`. English scenario definitions live in `data/scenarios`. The proposed intervention catalog is retained for later work.

## Historical transport infrastructure

The [transport catalog](../data/catalogs/transport-2000.json) anchors the Earth atlas to 2000. Each site has a stable ID, category, display name, location, a representative WGS 84 point and links documenting the period. Port points represent parts of a larger harbor. Hamburg is marked at Burchardkai and Singapore at Tanjong Pagar, both in container service before 2000. Hong Kong's airport is marked at Chek Lap Kok, where commercial operations began in 1998. Prague's airport uses its Ruzyně name from before the 2012 renaming.

Port call counts refer to the full harbor in calendar year 2000. The source counts calls by oceangoing container vessels of at least 1,000 gross tons. Port calls, terminal throughput and modeled capacity are different measurements. This atlas displays observed port calls and uses representative markers. The simulation requires additional evidence and route definitions before it can settle traffic at these sites. [U.S. Bureau of Transportation Statistics, world container vessel calls in 2000](https://www.bts.gov/archive/publications/us_international_trade_and_freight_transportation_trends/2003/table_14)

Add sites with a reference confirming operation in 2000 and a point for the site that was in use at the time. For renamed or relocated sites, use the period name and location. Modern extensions can enter later as dated changes once the atlas supports changes over time.

## Updating base geography

Use the Natural Earth v5.1.1 shapefiles with their DBF, SHX, PRJ and encoding sidecars. Place the year-2000 World Bank API responses in the same directory as **pop.json**, **area.json** and **gdp.json**. The generator validates the reference year and the shared outer edges. It uses Mapshaper 0.6.121 as a build-time tool.

Install the preparation tool outside the web dependencies, then run the generator from the repository root.

    npm install --prefix .local/atlas-tools --ignore-scripts mapshaper@0.6.121
    node scripts/prepare-maps.mjs <input-dir> web/public/maps .local/atlas-tools/node_modules/mapshaper/bin/mapshaper

Use the [World Bank API](https://datahelpdesk.worldbank.org/knowledgebase/articles/898581-api-basic-call-structures) with date=2000, per_page=350 and format=json. Request each indicator separately.

## Parliamentary election rules

| Country | Chamber | Ordinary term | First recorded polling date after start |
| --- | --- | --- | --- |
| Czechia | Chamber of Deputies | Four years | 15 June 2002, the second day of voting |
| Germany | Bundestag | Four years | 22 September 2002 |
| Norway | Storting | Four years | 10 September 2001 |

The scenario provides the sources for both the law and the first election. For subsequent ordinary elections, the simulation projects the third Saturday in June for Czechia, the fourth Sunday in September for Germany and the second Monday in September for Norway. These are scheduling conventions for the model. The countries’ legal windows and appointment procedures allow dates to vary. Snap elections, bicameral election cycles and changes to voting systems are outside the current model.

Each optional term-length amendment supplies an effective date and a new term in years. The schedule recalculates from the last election when the amendment takes effect. An overdue poll takes place on the effective date. Archived snapshots preserve the schedule and law that applied at their own dates.
