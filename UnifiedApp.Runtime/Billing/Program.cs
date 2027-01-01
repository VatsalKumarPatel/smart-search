DemoHost.Run(args, new Dictionary<string, string[]>
{
    ["invoices"] = ["INV-201|3400", "INV-202|850", "INV-203|1200", "INV-204|650", "INV-205|3200", "INV-206|2750", "INV-207|4000", "INV-208|5800"],
    ["payments"] = ["PAY-801|900", "PAY-802|500", "PAY-803|2100"],
    ["refunds"] = ["REF-101|600", "REF-102|320", "REF-103|450"],
});
