# Seeds fake demo data through the running API (so every module's business rules are respected).
#   dotnet run --project src/Library.Api        # in one terminal
#   ./scripts/seed.ps1                          # in another
param([string]$BaseUrl = "http://localhost:5080")

$ErrorActionPreference = "Stop"

function Post($path, $body) {
    Invoke-RestMethod -Method Post -Uri "$BaseUrl$path" -ContentType "application/json" -Body ($body | ConvertTo-Json -Depth 5)
}
function Get($path) { Invoke-RestMethod -Method Get -Uri "$BaseUrl$path" }

if ((Get "/api/staff").Count -gt 0) {
    Write-Host "Database already has data, skipping seed." -ForegroundColor Yellow
    return
}

Write-Host "Staff..."
$director = Post "/api/staff" @{ fullName = "Mona Hassan";  email = "mona@library.test";  phone = "01000000001"; role = "Director" }
$sup1     = Post "/api/staff" @{ fullName = "Ahmed Samir";  email = "ahmed@library.test"; phone = "01000000002"; role = "SectionSupervisor" }
$sup2     = Post "/api/staff" @{ fullName = "Salma Adel";   email = "salma@library.test"; phone = "01000000003"; role = "SectionSupervisor" }
$lib1     = Post "/api/staff" @{ fullName = "Omar Khaled";  email = "omar@library.test";  phone = "01000000004"; role = "Librarian" }

Write-Host "Sections..."
$science    = Post "/api/sections" @{ name = "Science";    description = "Physics, chemistry, biology"; location = "Floor 1 - A" }
$literature = Post "/api/sections" @{ name = "Literature"; description = "Novels and poetry";           location = "Floor 1 - B" }
$children   = Post "/api/sections" @{ name = "Children";   description = "Books for kids";              location = "Floor 2" }
$tech       = Post "/api/sections" @{ name = "Technology"; description = "Programming and IT";          location = "Floor 2 - C" }
Invoke-RestMethod -Method Put -Uri "$BaseUrl/api/sections/$($science.id)/supervisor"    -ContentType "application/json" -Body (@{ staffId = $sup1.id } | ConvertTo-Json) | Out-Null
Invoke-RestMethod -Method Put -Uri "$BaseUrl/api/sections/$($tech.id)/supervisor"       -ContentType "application/json" -Body (@{ staffId = $sup1.id } | ConvertTo-Json) | Out-Null
Invoke-RestMethod -Method Put -Uri "$BaseUrl/api/sections/$($literature.id)/supervisor" -ContentType "application/json" -Body (@{ staffId = $sup2.id } | ConvertTo-Json) | Out-Null
Invoke-RestMethod -Method Put -Uri "$BaseUrl/api/sections/$($children.id)/supervisor"   -ContentType "application/json" -Body (@{ staffId = $director.id } | ConvertTo-Json) | Out-Null

Write-Host "Books..."
$catalog = @(
    @("9780553380163", "A Brief History of Time",          "Stephen Hawking",     "Bantam",            1988, $science.id,    2, 3),
    @("9780465025251", "Cosmos",                            "Carl Sagan",          "Ballantine",        1980, $science.id,    2, 2),
    @("9780141439518", "Pride and Prejudice",               "Jane Austen",         "Penguin",           1813, $literature.id, 2, 3),
    @("9780061120084", "To Kill a Mockingbird",             "Harper Lee",          "Harper",            1960, $literature.id, 2, 2),
    @("9780451524935", "1984",                              "George Orwell",       "Signet",            1949, $literature.id, 3, 4),
    @("9780064400558", "Charlotte's Web",                   "E. B. White",         "HarperCollins",     1952, $children.id,   2, 2),
    @("9780156012195", "The Little Prince",                 "Antoine de Saint-Exupery", "Harcourt",     1943, $children.id,   2, 3),
    @("9780132350884", "Clean Code",                        "Robert C. Martin",    "Prentice Hall",     2008, $tech.id,       2, 2),
    @("9780321125217", "Domain-Driven Design",              "Eric Evans",          "Addison-Wesley",    2003, $tech.id,       2, 1),  # 1 copy < minimum 2 -> shows up as a shortage
    @("9780135957059", "The Pragmatic Programmer",          "Andrew Hunt",         "Addison-Wesley",    2019, $tech.id,       2, 2)
)
$books = foreach ($b in $catalog) {
    Post "/api/books" @{ isbn = $b[0]; title = $b[1]; author = $b[2]; publisher = $b[3]; publishedYear = $b[4]; sectionId = $b[5]; minimumCopies = $b[6]; initialCopies = $b[7] }
}

Write-Host "Members..."
$m1 = Post "/api/members" @{ fullName = "Youssef Ali";   email = "youssef@mail.test"; phone = "01100000001"; type = "Student" }
$m2 = Post "/api/members" @{ fullName = "Nour Ibrahim";  email = "nour@mail.test";    phone = "01100000002"; type = "Regular" }
$m3 = Post "/api/members" @{ fullName = "Laila Mahmoud"; email = "laila@mail.test";   phone = "01100000003"; type = "Premium" }
$m4 = Post "/api/members" @{ fullName = "Karim Tarek";   email = "karim@mail.test";   phone = "01100000004"; type = "Regular" }
Post "/api/members/$($m4.id)/suspend" @{ reason = "Demo: repeated late returns" } | Out-Null

Write-Host "Loans..."
function FirstCopyId($book) { (Get "/api/books/$($book.id)").copies | Where-Object { $_.status -eq "Available" } | Select-Object -First 1 -ExpandProperty id }
$loan1 = Post "/api/loans" @{ copyId = (FirstCopyId $books[0]); memberId = $m1.id; staffId = $lib1.id }
$loan2 = Post "/api/loans" @{ copyId = (FirstCopyId $books[2]); memberId = $m2.id; staffId = $lib1.id }
$loan3 = Post "/api/loans" @{ copyId = (FirstCopyId $books[7]); memberId = $m3.id; staffId = $lib1.id }
Post "/api/loans/$($loan3.id)/return" @{ staffId = $lib1.id; damaged = $false } | Out-Null

Write-Host "Purchase orders..."
$po = Post "/api/purchase-orders" @{ supplierName = "Dar El Shorouk"; staffId = $sup1.id; lines = @(@{ bookId = $books[8].id; quantity = 2; unitPrice = 450 }) }
Post "/api/purchase-orders/$($po.id)/submit"  @{} | Out-Null
Post "/api/purchase-orders/$($po.id)/receive" @{} | Out-Null

Write-Host "Done. Open $BaseUrl/scalar/v1 to explore." -ForegroundColor Green
