using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DonationRecordSystem
{
    public enum DonationStatus { Pending, Approved, Rejected }

    public interface IManageDonations
    {
        void ApproveDonation(int donationId);
        void RejectDonation(int donationId);
        void DeleteDonor(string donorFullName);
        void DeleteDonation(int donationId);
    }

    public class User
    {
        public string FullName { get; set; }
        public string PasswordEncrypted { get; set; }

        public User() { }

        public User(string fullName, string plainPassword)
        {
            FullName = fullName?.Trim();
            PasswordEncrypted = Program.Encrypt(plainPassword ?? "");
        }

        public virtual void AccessSystem()
        {
            Console.WriteLine($"Hello {FullName}, you have access.");
        }

        public bool CheckPassword(string plain)
        {
            return Program.Encrypt(plain) == PasswordEncrypted;
        }
    }


    public class Donor : User
    {
        public string Contact { get; set; }
        public string Address { get; set; }

        public Donor() { }

        public Donor(string fullName, string plainPassword, string contact, string address)
            : base(fullName, plainPassword)
        {
            Contact = contact;
            Address = address;
        }

        public override void AccessSystem()
        {
            Console.WriteLine($"Welcome Donor {FullName}!");
        }


        public string ToFileLine()
        {
            return $"{Escape(FullName)}|{Escape(PasswordEncrypted)}|{Escape(Contact)}|{Escape(Address)}";
        }

        public static Donor FromFileLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return null;
            var parts = line.Split('|');
            if (parts.Length < 4) return null;
            return new Donor
            {
                FullName = Unescape(parts[0]),
                PasswordEncrypted = Unescape(parts[1]),
                Contact = Unescape(parts[2]),
                Address = Unescape(parts[3])
            };
        }

        private static string Escape(string s) => (s ?? "").Replace("|", "¦");
        private static string Unescape(string s) => (s ?? "").Replace("¦", "|");
    }


    public class Admin : User, IManageDonations
    {
        public string Username { get; set; }

        public Admin() { }

        public Admin(string username, string plainPassword)
            : base(username, plainPassword)
        {
            Username = username?.Trim();

            FullName = username;
        }

        public override void AccessSystem()
        {
            Console.WriteLine($"Admin {Username} logged in. Full system control granted.");
        }

        public void ApproveDonation(int donationId)
        {
            var pending = Storage.LoadPending();
            var rec = pending.FirstOrDefault(d => d.DonationID == donationId);
            if (rec == null) return;
            rec.Status = DonationStatus.Approved;
            var approved = Storage.LoadApproved();
            approved.Add(rec);
            pending.Remove(rec);
            Storage.SaveApproved(approved);
            Storage.SavePending(pending);
        }

        public void RejectDonation(int donationId)
        {
            var pending = Storage.LoadPending();
            var rec = pending.FirstOrDefault(d => d.DonationID == donationId);
            if (rec == null) return;
            rec.Status = DonationStatus.Rejected;
            var rejected = Storage.LoadRejected();
            rejected.Add(rec);
            pending.Remove(rec);
            Storage.SaveRejected(rejected);
            Storage.SavePending(pending);
        }

        public void DeleteDonor(string donorFullName)
        {
            var donors = Storage.LoadDonors();
            var target = donors.FirstOrDefault(d => string.Equals(d.FullName, donorFullName, StringComparison.OrdinalIgnoreCase));
            if (target == null) return;

            Storage.BackupDeleted($"DELETED DONOR: {target.FullName} | Contact: {target.Contact} | Address: {target.Address}");

            donors.Remove(target);
            Storage.SaveDonors(donors);

            var pending = Storage.LoadPending();
            var approved = Storage.LoadApproved();
            var rejected = Storage.LoadRejected();

            var allToRemove = pending.Concat(approved).Concat(rejected)
                .Where(r => string.Equals(r.DonorName, donorFullName, StringComparison.OrdinalIgnoreCase)).ToList();

            foreach (var d in allToRemove) Storage.BackupDeleted($"DELETED DONATION: {d}");

            pending.RemoveAll(r => string.Equals(r.DonorName, donorFullName, StringComparison.OrdinalIgnoreCase));
            approved.RemoveAll(r => string.Equals(r.DonorName, donorFullName, StringComparison.OrdinalIgnoreCase));
            rejected.RemoveAll(r => string.Equals(r.DonorName, donorFullName, StringComparison.OrdinalIgnoreCase));

            Storage.SavePending(pending);
            Storage.SaveApproved(approved);
            Storage.SaveRejected(rejected);
        }

        public void DeleteDonation(int donationId)
        {
            var pending = Storage.LoadPending();
            var approved = Storage.LoadApproved();
            var rejected = Storage.LoadRejected();

            var rec = pending.FirstOrDefault(r => r.DonationID == donationId);
            if (rec != null)
            {
                Storage.BackupDeleted($"DELETED DONATION: {rec}");
                pending.Remove(rec);
                Storage.SavePending(pending);
                return;
            }

            rec = approved.FirstOrDefault(r => r.DonationID == donationId);
            if (rec != null)
            {
                Storage.BackupDeleted($"DELETED DONATION: {rec}");
                approved.Remove(rec);
                Storage.SaveApproved(approved);
                return;
            }

            rec = rejected.FirstOrDefault(r => r.DonationID == donationId);
            if (rec != null)
            {
                Storage.BackupDeleted($"DELETED DONATION: {rec}");
                rejected.Remove(rec);
                Storage.SaveRejected(rejected);
                return;
            }
        }
    }


    public class DonationRecord
    {
        public int DonationID { get; set; }
        public string DonorName { get; set; }
        public string DonationType { get; set; }
        public double Amount { get; set; }             
        public string ItemDescription { get; set; }     
        public int Quantity { get; set; }               
        public DateTime? ExpirationDate { get; set; }
        public DonationStatus Status { get; set; }
        public DateTime DateSubmitted { get; set; }

        public DonationRecord()
        {
            DateSubmitted = DateTime.Now;
            Status = DonationStatus.Pending;
            Quantity = 1; // Default quantity
        }

        public string ToFileLine()
        {
            return $"{DonationID}|{Escape(DonorName)}|{Escape(DonationType)}|{Amount}|{Escape(ItemDescription)}|{Quantity}|{(ExpirationDate.HasValue ? ExpirationDate.Value.ToString("o") : "")}|{Status}|{DateSubmitted.ToString("o")}";
        }

        public static DonationRecord FromFileLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return null;
            var parts = line.Split('|');
            if (parts.Length < 9) return null;

            var rec = new DonationRecord
            {
                DonationID = int.TryParse(parts[0], out var id) ? id : 0,
                DonorName = Unescape(parts[1]),
                DonationType = Unescape(parts[2]),
                Amount = double.TryParse(parts[3], out var amt) ? amt : 0,
                ItemDescription = Unescape(parts[4]),
                Quantity = int.TryParse(parts[5], out var q) ? q : 1,
                ExpirationDate = DateTime.TryParse(parts[6], null, DateTimeStyles.RoundtripKind, out var ed) ? (DateTime?)ed : null,
                Status = Enum.TryParse(parts[7], out DonationStatus st) ? st : DonationStatus.Pending,
                DateSubmitted = DateTime.TryParse(parts[8], null, DateTimeStyles.RoundtripKind, out var ds) ? ds : DateTime.Now
            };

            return rec;
        }

        public override string ToString()
        {
            if (DonationType == "Monetary")
                return $"[{DonationID}] {DonorName} — Php {Amount} ({Status}) on {DateSubmitted.ToShortDateString()}";
            else
            {
                string exp = ExpirationDate.HasValue ? $" | Exp: {ExpirationDate.Value.ToShortDateString()}" : "";
                return $"[{DonationID}] {DonorName} — '{ItemDescription}' x{Quantity} ({DonationType}){exp} ({Status}) on {DateSubmitted.ToShortDateString()}";
            }
        }

        private static string Escape(string s) => (s ?? "").Replace("|", "¦");
        private static string Unescape(string s) => (s ?? "").Replace("¦", "|");

    }


    public static class Storage
    {
        public static readonly string BaseFolder = Path.Combine(@"C:\Users\User\source\repos\Contapay_H4(Final Proj)");
        public static readonly string DonorsFile = Path.Combine(BaseFolder, "donor_accounts.txt");
        public static readonly string PendingFile = Path.Combine(BaseFolder, "pending.txt");
        public static readonly string ApprovedFile = Path.Combine(BaseFolder, "approved.txt");
        public static readonly string RejectedFile = Path.Combine(BaseFolder, "rejected.txt");
        public static readonly string AdminFile = Path.Combine(BaseFolder, "admin_accounts.txt");
        public static readonly string BackupFile = Path.Combine(BaseFolder, "backup_deleted.txt");

        public static void Ensure()
        {
            Directory.CreateDirectory(BaseFolder);
            if (!File.Exists(DonorsFile)) File.WriteAllText(DonorsFile, "");
            if (!File.Exists(PendingFile)) File.WriteAllText(PendingFile, "");
            if (!File.Exists(ApprovedFile)) File.WriteAllText(ApprovedFile, "");
            if (!File.Exists(RejectedFile)) File.WriteAllText(RejectedFile, "");
            if (!File.Exists(AdminFile)) File.WriteAllText(AdminFile, "");
            if (!File.Exists(BackupFile)) File.WriteAllText(BackupFile, "");
        }

        public static List<Donor> LoadDonors()
        {
            Ensure();
            var list = new List<Donor>();
            foreach (var line in File.ReadAllLines(DonorsFile))
            {
                var d = Donor.FromFileLine(line);
                if (d != null) list.Add(d);
            }
            return list;
        }

        public static void SaveDonors(List<Donor> donors)
        {
            Ensure();
            File.WriteAllLines(DonorsFile, donors.Select(d => d.ToFileLine()));
        }

        private static List<DonationRecord> LoadFrom(string path)
        {
            Ensure();
            var list = new List<DonationRecord>();
            if (!File.Exists(path)) return list;
            foreach (var line in File.ReadAllLines(path))
            {
                var r = DonationRecord.FromFileLine(line);
                if (r != null) list.Add(r);
            }
            return list;
        }

        public static List<DonationRecord> LoadPending() => LoadFrom(PendingFile);
        public static List<DonationRecord> LoadApproved() => LoadFrom(ApprovedFile);
        public static List<DonationRecord> LoadRejected() => LoadFrom(RejectedFile);

        private static void SaveTo(string path, List<DonationRecord> list)
        {
            Ensure();
            File.WriteAllLines(path, list.Select(x => x.ToFileLine()));
        }

        public static void SavePending(List<DonationRecord> list) => SaveTo(PendingFile, list);
        public static void SaveApproved(List<DonationRecord> list) => SaveTo(ApprovedFile, list);
        public static void SaveRejected(List<DonationRecord> list) => SaveTo(RejectedFile, list);

        public class AdminLine
        {
            public string Username;
            public string EncPass;
            public override string ToString() => $"{Username}|{EncPass}";
        }

        public static List<AdminLine> LoadAdmins()
        {
            Ensure();
            var list = new List<AdminLine>();
            foreach (var line in File.ReadAllLines(AdminFile))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var parts = line.Split('|');
                if (parts.Length < 2) continue;
                list.Add(new AdminLine { Username = parts[0].Replace("¦", "|"), EncPass = parts[1].Replace("¦", "|") });
            }
            return list;
        }

        public static void SaveAdmins(List<AdminLine> admins)
        {
            Ensure();
            File.WriteAllLines(AdminFile, admins.Select(a => $"{a.Username.Replace("|", "¦")}|{a.EncPass.Replace("|", "¦")}"));
        }

        public static void BackupDeleted(object item)
        {
            Ensure();
            using (var sw = new StreamWriter(BackupFile, true))
            {
                sw.WriteLine($"=== Backup ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===");
                sw.WriteLine(item?.ToString());
                sw.WriteLine("============================================");
            }
        }
    }


    class Program
    {
        public static string Encrypt(string pass)
        {
            if (pass == null) return "";
            var sb = new StringBuilder();
            foreach (var c in pass)
            {
                sb.Append((char)(c + 2));
            }
            return sb.ToString();
        }

        public static string ReadPasswordMasked()
        {
            var pass = new StringBuilder();
            ConsoleKeyInfo key;
            while (true)
            {
                key = Console.ReadKey(true);
                if (key.Key == ConsoleKey.Enter) break;
                if (key.Key == ConsoleKey.Backspace)
                {
                    if (pass.Length > 0)
                    {
                        pass.Remove(pass.Length - 1, 1);
                        Console.Write("\b \b");
                    }
                }
                else
                {
                    pass.Append(key.KeyChar);
                    Console.Write("*");
                }
            }
            Console.WriteLine();
            return pass.ToString();
        }

        static void Main(string[] args)
        {
            Storage.Ensure();

            while (true)
            {
                Console.Clear();
                Console.WriteLine("=== Donation Record System ===");
                Console.WriteLine("1. Admin");
                Console.WriteLine("2. Donor");
                Console.WriteLine("3. Exit");
                Console.Write("Choose: ");
                var sel = Console.ReadLine()?.Trim();
                if (sel == "1") AdminEntry();
                else if (sel == "2") DonorEntry();
                else if (sel == "3") { Console.WriteLine("Goodbye."); break; }
                else { Console.WriteLine("Invalid option. Press Enter."); Console.ReadLine(); }
            }
        }

        static void DonorEntry()
        {
            Console.Clear();
            Console.WriteLine("=== Donor ===");
            Console.Write("Enter your FULL NAME: ");
            var name = Console.ReadLine()?.Trim();
            if (string.IsNullOrWhiteSpace(name)) { Console.WriteLine("Name required. Press Enter."); Console.ReadLine(); return; }

            var donors = Storage.LoadDonors();
            var found = donors.FirstOrDefault(d => string.Equals(d.FullName, name, StringComparison.OrdinalIgnoreCase));
            if (found == null)
            {
                Console.WriteLine("\nYou are not registered. Proceeding to registration.");
                RegisterDonor(name);
                return;
            }

            Console.Write("Enter Password: ");
            var pass = ReadPasswordMasked();
            if (!found.CheckPassword(pass))
            {
                Console.WriteLine("Incorrect password. Press Enter.");
                Console.ReadLine();
                return;
            }

            DonorDashboard(found);
        }

        static void RegisterDonor(string suggestedName = "")
        {
            Console.Clear();
            Console.WriteLine("=== Donor Registration ===");
            string name = suggestedName;
            if (string.IsNullOrWhiteSpace(name))
            {
                Console.Write("Full Name: ");
                name = Console.ReadLine()?.Trim();
            }
            while (string.IsNullOrWhiteSpace(name))
            {
                Console.Write("Full Name (required): ");
                name = Console.ReadLine()?.Trim();
            }

            Console.Write("Create Password: ");
            var pass = ReadPasswordMasked();
            while (string.IsNullOrWhiteSpace(pass))
            {
                Console.Write("Password (required): ");
                pass = ReadPasswordMasked();
            }

            Console.Write("Contact Number (11 digits, start with 09): ");
            var contact = Console.ReadLine()?.Trim();
            while (!IsValidContact(contact))
            {
                Console.Write("Invalid contact. Enter again: ");
                contact = Console.ReadLine()?.Trim();
            }

            Console.Write("Address: ");
            var address = Console.ReadLine()?.Trim();

            var donors = Storage.LoadDonors();
            if (donors.Any(d => string.Equals(d.FullName, name, StringComparison.OrdinalIgnoreCase)))
            {
                Console.WriteLine("A donor with that name already exists. Press Enter.");
                Console.ReadLine();
                return;
            }

            var donor = new Donor(name, pass, contact, address);
            donors.Add(donor);
            Storage.SaveDonors(donors);

            Console.WriteLine("\nRegistration complete. Press Enter to go to donor dashboard.");
            Console.ReadLine();
            DonorDashboard(donor);
        }

        static void DonorDashboard(Donor donor)
        {
            while (true)
            {
                Console.Clear();
                donor.AccessSystem();
                Console.WriteLine("1. View Registration Details");
                Console.WriteLine("2. View My Donations & Status");
                Console.WriteLine("3. Make a Donation");
                Console.WriteLine("4. Logout");
                Console.Write("Choose: ");
                var c = Console.ReadLine()?.Trim();
                if (c == "1")
                {
                    Console.Clear();
                    Console.WriteLine("--- Your Registration ---");
                    Console.WriteLine($"Full Name: {donor.FullName}");
                    Console.WriteLine($"Contact: {donor.Contact}");
                    Console.WriteLine($"Address: {donor.Address}");
                    Console.WriteLine("\nPress Enter.");
                    Console.ReadLine();
                }
                else if (c == "2")
                {
                    Console.Clear();
                    ShowDonorDonations(donor.FullName);
                    Console.WriteLine("\nPress Enter.");
                    Console.ReadLine();
                }
                else if (c == "3")
                {
                    MakeDonation(donor.FullName);
                }
                else if (c == "4")
                {
                    Console.WriteLine("Logging out...");
                    System.Threading.Thread.Sleep(300);
                    break;
                }
                else
                {
                    Console.WriteLine("Invalid. Press Enter.");
                    Console.ReadLine();
                }
            }
        }

        static void ShowDonorDonations(string donorFullName)
        {
            var pending = Storage.LoadPending();
            var approved = Storage.LoadApproved();
            var rejected = Storage.LoadRejected();

            var all = pending.Concat(approved).Concat(rejected)
                .Where(d => string.Equals(d.DonorName, donorFullName, StringComparison.OrdinalIgnoreCase))
                .OrderBy(d => d.DateSubmitted)
                .ToList();

            if (!all.Any())
            {
                Console.WriteLine("You have no donations yet.");
                return;
            }

            Console.WriteLine("--- Your Donations ---");
            Console.WriteLine($"{"ID",4} {"Type",-9} {"Amt/Item",-25} {"Qty",-5} {"Exp",-12} {"Status",-9} {"Date",-10}");
            Console.WriteLine(new string('-', 90));

            foreach (var d in all)
            {
                string amtOrItem = d.DonationType == "Monetary" ? $"Php {d.Amount}" : Truncate(d.ItemDescription, 25);
                string qty = d.DonationType == "In-kind" ? d.Quantity.ToString() : "-";
                string exp = d.ExpirationDate.HasValue ? d.ExpirationDate.Value.ToShortDateString() : "-";

                Console.WriteLine($"{d.DonationID,4} {d.DonationType,-9} {amtOrItem,-25} {qty,-5} {exp,-12} {d.Status,-9} {d.DateSubmitted.ToShortDateString(),-10}");
            }
        }


        static void MakeDonation(string donorFullName)
        {
            Console.Clear();
            Console.WriteLine("--- Make a Donation ---");
            Console.WriteLine("1. Money");
            Console.WriteLine("2. Item");
            Console.Write("Choice: ");
            var choice = Console.ReadLine()?.Trim();

            var rec = new DonationRecord
            {
                DonorName = donorFullName,
                DateSubmitted = DateTime.Now,
                Status = DonationStatus.Pending
            };

            if (choice == "1")
            {
                rec.DonationType = "Monetary";
                Console.Write("Enter Amount (Php): ");
                var s = Console.ReadLine();
                while (!double.TryParse(s, out var v) || v <= 0)
                {
                    Console.Write("Invalid amount. Enter again: ");
                    s = Console.ReadLine();
                }
                rec.Amount = double.Parse(s);
                rec.ItemDescription = "";
                rec.ExpirationDate = null;
            }
            else 
            {
                rec.DonationType = "Item";
                Console.Write("Enter Description: ");
                rec.ItemDescription = Console.ReadLine()?.Trim();

                Console.Write("Enter Quantity: ");
                var qtyInput = Console.ReadLine()?.Trim();
                while (!int.TryParse(qtyInput, out var q) || q <= 0)
                {
                    Console.Write("Invalid quantity. Enter again: ");
                    qtyInput = Console.ReadLine()?.Trim();
                }
                rec.Quantity = int.Parse(qtyInput);

                Console.Write("Is this FOOD? (y/n): ");
                var isFood = Console.ReadLine()?.Trim().ToLower();
                if (isFood == "y" || isFood == "yes")
                {
                    Console.Write("Enter expiration date (YYYY-MM-DD): ");
                    var ed = Console.ReadLine()?.Trim();
                    DateTime parsed;
                    while (!DateTime.TryParseExact(ed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                    {
                        Console.Write("Invalid. Enter expiration date (YYYY-MM-DD): ");
                        ed = Console.ReadLine()?.Trim();
                    }
                    rec.ExpirationDate = DateTime.ParseExact(ed, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                }
                else rec.ExpirationDate = null;

                rec.Amount = 0;
            }



            var allExisting = Storage.LoadPending().Concat(Storage.LoadApproved()).Concat(Storage.LoadRejected()).ToList();
            rec.DonationID = allExisting.Any() ? allExisting.Max(x => x.DonationID) + 1 : 1;

            var pending = Storage.LoadPending();
            pending.Add(rec);
            Storage.SavePending(pending);

            Console.WriteLine("\nDonation submitted and set to PENDING. Press Enter.");
            Console.ReadLine();
        }


        static void AdminEntry()
        {
            Console.Clear();
            Console.WriteLine("=== Admin Login ===");

            var admins = Storage.LoadAdmins();


            if (!admins.Any())
            {
                Console.WriteLine("No admin account found. Create initial admin account now.");
                Console.Write("Username: ");
                var u = Console.ReadLine()?.Trim();
                Console.Write("Password: ");
                var p = ReadPasswordMasked();
                var a = new Storage.AdminLine { Username = u.Replace("|", "¦"), EncPass = Encrypt(p) };
                admins.Add(a);
                Storage.SaveAdmins(admins);
                Console.WriteLine("Admin account created. Press Enter.");
                Console.ReadLine();
            }

            Console.Write("Username: ");
            var username = Console.ReadLine()?.Trim();
            Console.Write("Password: ");
            var password = ReadPasswordMasked();

            admins = Storage.LoadAdmins();
            var found = admins.FirstOrDefault(a => string.Equals(a.Username, username, StringComparison.OrdinalIgnoreCase)
                && a.EncPass == Encrypt(password));

            if (found == null)
            {
                Console.WriteLine("Invalid credentials. Press Enter.");
                Console.ReadLine();
                return;
            }

            var admin = new Admin(found.Username, password);
            AdminDashboard(admin);
        }

        static void AdminDashboard(Admin admin)
        {
            while (true)
            {
                Console.Clear();
                admin.AccessSystem();
                Console.WriteLine("1. View Registered Donors");
                Console.WriteLine("2. View Pending Donations");
                Console.WriteLine("3. View Approved Donations");
                Console.WriteLine("4. View Rejected Donations");
                Console.WriteLine("5. Approve/Reject Pending");
                Console.WriteLine("6. Delete Donor or Donation");
                Console.WriteLine("7. Create Admin Account");
                Console.WriteLine("8. Search");
                Console.WriteLine("9. Logout");
                Console.Write("Choose: ");
                var c = Console.ReadLine()?.Trim();

                if (c == "1")
                {
                    Console.Clear();
                    ShowRegisteredDonors();
                    Console.WriteLine("\nPress Enter.");
                    Console.ReadLine();
                }
                else if (c == "2")
                {
                    Console.Clear();
                    ShowList(Storage.LoadPending(), "PENDING DONATIONS");
                    Console.WriteLine("\nPress Enter.");
                    Console.ReadLine();
                }
                else if (c == "3")
                {
                    Console.Clear();
                    ShowList(Storage.LoadApproved(), "APPROVED DONATIONS");
                    Console.WriteLine("\nPress Enter.");
                    Console.ReadLine();
                }
                else if (c == "4")
                {
                    Console.Clear();
                    ShowList(Storage.LoadRejected(), "REJECTED DONATIONS");
                    Console.WriteLine("\nPress Enter.");
                    Console.ReadLine();
                }
                else if (c == "5")
                {
                    ApproveRejectFlow(admin);
                }
                else if (c == "6")
                {
                    DeleteFlow(admin);
                }
                else if (c == "7")
                {
                    CreateAdminAccount();
                }
                else if (c == "8")
                {
                    AdminSearch();   
                }
                else if (c == "9")
                {
                    Console.WriteLine("Logging out...");
                    System.Threading.Thread.Sleep(300);
                    break;
                }
                else
                {
                    Console.WriteLine("Invalid. Press Enter.");
                    Console.ReadLine();
                }
            }
        }
        static void AdminSearch()
        {
            Console.Clear();
            Console.WriteLine("==Search==");
            Console.Write("Enteter Donor name or donation ID: ");
            var input = Console.ReadLine();

            if (int.TryParse(input, out int id))
            {
                SearchDonationID(id);
            }
            else
            {
                SearchDonorName(input);
            }
            Console.WriteLine("Press Enter to proceed...");
            Console.ReadKey();

        }
        static void SearchDonationID(int id)
        {
            var pending = Storage.LoadPending();
            var approved = Storage.LoadApproved();
            var rejected = Storage.LoadRejected();

            var all = pending.Concat(approved).Concat(rejected).ToList();

            var d = all.FirstOrDefault(x => x.DonationID == id);

            if (d == null)
            {
                Console.WriteLine("\nNo donation found with that ID.");
                return;
            }

            Console.WriteLine("\n=== DONATION FOUND ===");
            Console.WriteLine($"ID: {d.DonationID}");
            Console.WriteLine($"Donor: {d.DonorName}");
            Console.WriteLine($"Type: {d.DonationType}");
            Console.WriteLine($"Amount: {d.Amount}");
            Console.WriteLine($"Item: {d.ItemDescription}");
            Console.WriteLine($"Quantity: {d.Quantity}");
            Console.WriteLine($"Expiration: {(d.ExpirationDate.HasValue ? d.ExpirationDate.Value.ToShortDateString() : "-")}");
            Console.WriteLine($"Status: {d.Status}");
            Console.WriteLine($"Date: {d.DateSubmitted.ToShortDateString()}");
        }
        static void SearchDonorName(string name)
        {
            var donors = Storage.LoadDonors()
                .Where(d => d.FullName.ToLower().Contains(name.ToLower()))
                .ToList();

            if (!donors.Any())
            {
                Console.WriteLine("\nNo donor found with that name.");
                return;
            }

            Console.WriteLine("\n=== DONORS FOUND ===");
            Console.WriteLine($"{"#",3} {"Full Name",-30} {"Contact",-12} {"Address",-30}");
            Console.WriteLine(new string('-', 80));

            int i = 1;
            foreach (var d in donors)
            {
                Console.WriteLine($"{i,3} {Truncate(d.FullName, 30),-30} {d.Contact,-12} {Truncate(d.Address, 30),-30}");
                i++;
            }
            ShowDonorDonationsForSearch(name);
        }
        static void ShowDonorDonationsForSearch(string donorName)
        {
            var pending = Storage.LoadPending();
            var approved = Storage.LoadApproved();
            var rejected = Storage.LoadRejected();

            var all = pending.Concat(approved).Concat(rejected)
                .Where(d => d.DonorName.Equals(donorName, StringComparison.OrdinalIgnoreCase))
                .OrderBy(d => d.DonationID)
                .ToList();

            if (!all.Any())
            {
                Console.WriteLine("   No donations found.");
                return;
            }

            Console.WriteLine("\n   --- DONATIONS ---");
            Console.WriteLine($"   {"ID",4} {"Type",-10} {"Amt/Item",-20} {"Qty",-5} {"Status",-10}");

            foreach (var d in all)
            {
                string amtOrItem = d.DonationType == "Monetary"
                    ? $"Php {d.Amount}"
                    : Truncate(d.ItemDescription, 20);

                string qty = d.DonationType == "Item" ? d.Quantity.ToString() : "-";

                Console.WriteLine($"   {d.DonationID,4} {d.DonationType,-10} {amtOrItem,-20} {qty,-5} {d.Status,-10}");
            }

            Console.WriteLine();
        }
        static void ShowRegisteredDonors()
        {
            var donors = Storage.LoadDonors();
            if (!donors.Any())
            {
                Console.WriteLine("No registered donors.");
                return;
            }
            Console.WriteLine("--- Registered Donors ---");
            Console.WriteLine($"{"#",3} {"Full Name",-30} {"Contact",-12} {"Address",-30}");
            Console.WriteLine(new string('-', 80));
            int i = 1;
            foreach (var d in donors)
            {
                Console.WriteLine($"{i,3} {Truncate(d.FullName, 30),-30} {d.Contact,-12} {Truncate(d.Address, 30),-30}");
                i++;
            }
        }

        static void ShowList(List<DonationRecord> list, string title)
        {
            Console.WriteLine($"--- {title} ---");
            if (!list.Any())
            {
                Console.WriteLine("None.");
                return;
            }

        
            Console.WriteLine($"{"ID",4} {"Donor",-25} {"Type",-9} {"Amt/Item",-25} {"Qty",-5} {"Exp",-12} {"Status",-9} {"Date",-10}");
            Console.WriteLine(new string('-', 120));

            foreach (var d in list.OrderBy(x => x.DonationID))
            {
                string amtOrItem = d.DonationType == "Monetary" ? $"Php {d.Amount}" : Truncate(d.ItemDescription, 25);
                string qty = d.DonationType == "Item" ? d.Quantity.ToString() : "-";
                string exp = d.ExpirationDate.HasValue ? d.ExpirationDate.Value.ToShortDateString() : "-";

                Console.WriteLine($"{d.DonationID,4} {Truncate(d.DonorName, 25),-25} {d.DonationType,-9} {amtOrItem,-25} {qty,-5} {exp,-12} {d.Status,-9} {d.DateSubmitted.ToShortDateString(),-10}");
            }
        }


        static void ApproveRejectFlow(Admin admin)
        {
            var pending = Storage.LoadPending();
            if (!pending.Any())
            {
                Console.WriteLine("No pending donations. Press Enter.");
                Console.ReadLine();
                return;
            }

            while (true)
            {
                Console.Clear();
                ShowList(pending, "PENDING DONATIONS");
                Console.WriteLine("\nEnter Donation ID to Approve/Reject (or 'b' to back): ");
                var sel = Console.ReadLine()?.Trim();
                if (sel?.ToLower() == "b") break;
                if (!int.TryParse(sel, out var id))
                {
                    Console.WriteLine("Invalid ID. Press Enter.");
                    Console.ReadLine();
                    continue;
                }

                var rec = pending.FirstOrDefault(x => x.DonationID == id);
                if (rec == null)
                {
                    Console.WriteLine("ID not found. Press Enter.");
                    Console.ReadLine();
                    continue;
                }

                Console.WriteLine($"\nSelected: {rec}");
                Console.Write("Approve (a) / Reject (r) / Back (b): ");
                var act = Console.ReadLine()?.Trim().ToLower();
                if (act == "a")
                {
                    admin.ApproveDonation(id);
                    Console.WriteLine("Approved. Press Enter.");
                    Console.ReadLine();
                }
                else if (act == "r")
                {
                    admin.RejectDonation(id);
                    Console.WriteLine("Rejected. Press Enter.");
                    Console.ReadLine();
                }
                else if (act == "b") { }
                else
                {
                    Console.WriteLine("Unknown. Press Enter.");
                    Console.ReadLine();
                }

                pending = Storage.LoadPending();
                if (!pending.Any()) { Console.WriteLine("No more pending. Press Enter."); Console.ReadLine(); break; }
            }
        }

        static void DeleteFlow(Admin admin)
        {
            Console.Clear();
            Console.WriteLine("--- Delete Menu ---");
            Console.WriteLine("1. Delete a Donor (and their donations)");
            Console.WriteLine("2. Delete a Donation (single)");
            Console.WriteLine("3. Back");
            Console.Write("Choose: ");
            var c = Console.ReadLine()?.Trim();
            if (c == "1")
            {
                DeleteDonor(admin);
            }
            else if (c == "2")
            {
                DeleteDonation(admin);
            }
            else return;
        }

        static void DeleteDonor(Admin admin)
        {
            var donors = Storage.LoadDonors();
            if (!donors.Any())
            {
                Console.WriteLine("No donors to delete. Press Enter.");
                Console.ReadLine();
                return;
            }

            ShowRegisteredDonors();
            Console.Write("\nEnter donor # (from list) to delete or 'b' to back: ");
            var sel = Console.ReadLine()?.Trim();
            if (sel?.ToLower() == "b") return;
            if (!int.TryParse(sel, out var idx) || idx < 1 || idx > donors.Count)
            {
                Console.WriteLine("Invalid selection. Press Enter.");
                Console.ReadLine();
                return;
            }

            var toDelete = donors[idx - 1];
            Console.WriteLine($"\nYou will delete donor: {toDelete.FullName} and all their donations. Confirm (y/n): ");
            var conf = Console.ReadLine()?.Trim().ToLower();
            if (conf != "y") { Console.WriteLine("Cancelled. Press Enter."); Console.ReadLine(); return; }

            admin.DeleteDonor(toDelete.FullName);
            Console.WriteLine("Deleted donor and their donations (backed up). Press Enter.");
            Console.ReadLine();
        }

        static void DeleteDonation(Admin admin)
        {
            Console.Clear();
            Console.WriteLine("--- All Donations ---");
            var pending = Storage.LoadPending();
            var approved = Storage.LoadApproved();
            var rejected = Storage.LoadRejected();
            var all = pending.Concat(approved).Concat(rejected).OrderBy(x => x.DonationID).ToList();

            if (!all.Any())
            {
                Console.WriteLine("No donations to delete. Press Enter.");
                Console.ReadLine();
                return;
            }

            Console.WriteLine($"{"ID",4} {"Donor",-25} {"Type",-9} {"Amt/Item",-20} {"Status",-9}");
            Console.WriteLine(new string('-', 80));
            foreach (var d in all)
            {
                string amtOrItem = d.DonationType == "Monetary" ? $"Php {d.Amount}" : Truncate(d.ItemDescription, 20);
                Console.WriteLine($"{d.DonationID,4} {Truncate(d.DonorName, 25),-25} {d.DonationType,-9} {amtOrItem,-20} {d.Status,-9}");
            }

            Console.Write("\nEnter Donation ID to delete (or 'b' to back): ");
            var sel = Console.ReadLine()?.Trim();
            if (sel?.ToLower() == "b") return;
            if (!int.TryParse(sel, out var id))
            {
                Console.WriteLine("Invalid. Press Enter.");
                Console.ReadLine();
                return;
            }

            var target = all.FirstOrDefault(x => x.DonationID == id);
            if (target == null)
            {
                Console.WriteLine("ID not found. Press Enter.");
                Console.ReadLine();
                return;
            }

            Console.Write($"Confirm delete donation [{id}]? (y/n): ");
            var conf2 = Console.ReadLine()?.Trim().ToLower();
            if (conf2 != "y") { Console.WriteLine("Cancelled. Press Enter."); Console.ReadLine(); return; }

            admin.DeleteDonation(id);
            Console.WriteLine("Deleted donation (backed up). Press Enter.");
            Console.ReadLine();
        }

        static void CreateAdminAccount()
        {
            var admins = Storage.LoadAdmins();
            Console.Write("New admin username: ");
            var u = Console.ReadLine()?.Trim();
            Console.Write("New admin password: ");
            var p = ReadPasswordMasked();
            if (string.IsNullOrWhiteSpace(u) || string.IsNullOrWhiteSpace(p))
            {
                Console.WriteLine("Invalid input. Press Enter.");
                Console.ReadLine();
                return;
            }

            if (admins.Any(a => string.Equals(a.Username, u, StringComparison.OrdinalIgnoreCase)))
            {
                Console.WriteLine("Username exists. Press Enter.");
                Console.ReadLine();
                return;
            }

            admins.Add(new Storage.AdminLine { Username = u.Replace("|", "¦"), EncPass = Encrypt(p) });
            Storage.SaveAdmins(admins);
            Console.WriteLine("Admin created. Press Enter.");
            Console.ReadLine();
        }

        static bool IsValidContact(string number)
        {
            if (string.IsNullOrWhiteSpace(number)) return false;
            if (number.Length != 11) return false;
            if (!number.StartsWith("09")) return false;
            foreach (var c in number) if (!char.IsDigit(c)) return false;
            return true;
        }

        static string Truncate(string s, int len)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= len ? s : s.Substring(0, len - 3) + "...";
        }
    }
}
