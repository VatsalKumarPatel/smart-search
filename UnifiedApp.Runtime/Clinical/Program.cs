DemoHost.Run(args, new Dictionary<string, string[]>
{
    ["visits"] = ["VIS-501|Radiology", "VIS-502|Cardiology", "VIS-503|General medicine", "VIS-504|Dental", "VIS-505|Pharmacy", "VIS-506|Radiology"],
    ["referrals"] = ["RF-301|Dental", "RF-302|Cardiology", "RF-303|Radiology"],
    ["tasks"] = ["Schedule review|Dev Shah", "Call reception|Zoya Roy", "Check room|Ken Lin"],
});
