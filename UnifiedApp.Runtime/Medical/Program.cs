DemoHost.Run(args, new Dictionary<string, string[]>
{
    ["records"] = ["REC-305|Lab report", "REC-306|Visit summary", "REC-307|Imaging", "REC-308|Referral", "REC-309|Lab report"],
    ["prescriptions"] = ["RX-110|East", "RX-112|Main", "RX-114|West"],
    ["tests"] = ["LAB-101|North", "LAB-102|South", "LAB-103|Central"],
});
