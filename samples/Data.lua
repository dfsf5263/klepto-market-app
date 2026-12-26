-- Written by the KleptoMarket app after every update. Money is copper per unit; cost and profit are for all the units.
KleptoMarketData = {
format = 1,
writtenAt = 1893604680,
takenAt = 1893604550,
houses = {
{ id = 111, name = "Alliance", takenAt = 1893604560 },
{ id = 117, name = "Blackwater", takenAt = 1893604550 },
},
-- Best first.
deals = {
{ type = "Flip", house = 111, item = 900001, variant = "", name = "Sample Flask", quality = "Common", units = 10, lowest = 5000, highest = 5200, mostToPay = 7125, cost = 51000, sell = 9000, profit = 34500, returnPercent = 67.6, confidence = "High" },
{ type = "BlackwaterToAlliance", house = 117, item = 900002, variant = "12722", name = "Sample Helm of the Bear", quality = "Uncommon", units = 1, lowest = 20000, highest = 20000, mostToPay = 47500, cost = 20000, sell = 60000, profit = 37000, returnPercent = 185, confidence = "Low" },
{ type = "Vendor", house = 111, item = 900003, variant = "", name = "Sample Ore", quality = "Uncommon", units = 20, lowest = 80, highest = 80, mostToPay = 104, cost = 1600, sell = 125, profit = 900, returnPercent = 56.3, confidence = "High" },
},
favorites = {
{ house = 111, item = 900001, variant = "", name = "Sample Flask", quality = "Common", atOrBelow = 8500 },
{ house = 117, item = 900002, variant = "12722", name = "Sample \"Quoted\" Helm of the Bear", atOrAbove = 70000 },
},
-- The last trade that arrived from each of the addon's lists, so it can forget those.
received = {
["1893500000-123456"] = 12,
},
-- By house: ";item:variant:cheapest:market:units" for everything listed, ending with ";".
prices = {
[111] = ";900001::9000:9100:400;900002:12722:60000:62000:3;",
[117] = ";900001::9000:9100:400;",
},
}
