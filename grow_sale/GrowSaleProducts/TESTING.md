# Manual testing checklist

Run with `dotnet run` and use the logins in `README.md`. Sample jobs need `Demo:Enabled` set to `true`.

## Build and public site

- [x] `dotnet build` completes with zero errors and warnings.
- [x] Home, Services, Works, About, FAQ, Contact, Privacy, Estimator and Track render.
- [x] `sitemap.xml` and `robots.txt` are served, and an unknown URL shows the friendly 404 page.
- [x] Invalid enquiry fields display server validation messages.
- [x] A valid enquiry from a logged-in user is saved and shows the WhatsApp follow-up link.

## Roles and access

- [x] Anonymous access to `/Admin` and `/Customer` pages redirects to login, and `/api/enquiries` returns 401.
- [x] Each role lands on the right page after login.
- [x] Every staff and customer page was opened with all four roles: allowed roles get the page and the rest get Access Denied.
- [x] A designer or production user cannot open a job that is not assigned to them.
- [x] A customer cannot open another customer's quotation, order, proof or invoice (404).
- [x] A customer never sees a draft quotation.
- [x] A POST without an anti-forgery token is refused (400).

## Workflow

- [x] Register a customer; the enquiry form is pre-filled and the enquiry appears for the admin.
- [x] Create a quotation from the enquiry; the totals with discount and GST are correct.
- [x] Send the quotation; the customer is notified and accepts it.
- [x] Convert it to an order; converting twice does not create a second order.
- [x] Assign a designer and production staff; both are notified.
- [x] Stage rules hold: a designer cannot mark Delivered and production cannot skip stages or deliver.
- [x] Proof upload rejects a `.exe`, and accepts an image that moves the job to Proof Approval.
- [x] Requesting changes needs feedback text and returns the job to design; approval moves it to production.
- [x] Messages work both ways and HTML in a message is encoded.
- [x] Material usage reduces stock, and using more than is in stock is refused.
- [x] Tracking refuses the wrong phone number and shows the stage with no prices for the right one.
- [x] Invoice total matches the quotation, overpayment is refused, and partial then full payment update the status.
- [x] Invoice and quotation print views render.
- [x] A review is refused before delivery, and waits for approval after it.
- [x] Delivering the order marks the original enquiry Completed.

## Customer ease of use

- [x] A visitor who opens the quote form is sent to login, then back to the form, including through sign-up.
- [x] A visitor cannot post an enquiry without logging in.
- [x] A customer can get a quote with only a service, name and phone number.
- [x] Missing fields, low quantity and "Something else" show plain messages.
- [x] The thank-you page gives a reference number and the next steps.
- [x] Sign-up needs only name, phone, email and password.
- [x] The account page lists what the customer needs to do.
- [x] A known customer does not retype their details on the quote form.
- [x] The design appears on the order page with one approve button.
- [x] A delivered order offers Order again, which fills in the quote form.
- [x] Customer pages have no sideways scrolling at phone width.

## Administration

- [x] The default admin logs in, and a changed password survives a restart.
- [x] Admin creates a staff user who can log in; a deactivated user cannot.
- [x] Admin cannot remove their own Admin role.
- [x] The audit log records user deactivation.
- [x] Reports render and CSV export downloads.

## Not tested

- [ ] With a SQL Server connection configured, run `dotnet ef database update` and verify the production profile starts. The checked-in migrations were generated for SQLite.
- [ ] Password recovery by email, which needs working SMTP settings.
- [ ] Replace placeholder contact data and images before demonstration.
