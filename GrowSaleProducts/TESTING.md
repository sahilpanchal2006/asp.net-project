# Manual testing checklist

Run with `dotnet run` and use the logins in `README.md`. Sample jobs need `Demo:Enabled` set to `true`.

## Build and public site

- [x] `dotnet build` completes with zero errors and warnings.
- [x] Home, Services, Works, About, FAQ, Contact, Privacy, Estimator and Track render.
- [x] `sitemap.xml` and `robots.txt` are served, and an unknown URL shows the friendly 404 page.
- [x] Invalid enquiry fields display server validation messages.
- [x] A valid enquiry from a logged-in user is saved and shows the reference number.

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

## Print Design Checker

- [x] Visitors are sent to login. Files can be chosen with the file picker; drag and drop is wired to the same input.
- [x] JPG, PNG, WEBP and PDF are accepted. A `.exe`, a renamed `.exe`, a PNG named `.jpg`, a damaged PNG and a 26 MB file are refused with a plain message, and no result is saved.
- [x] Stored files have random names and cannot be opened by URL. Another customer, an unassigned designer and production staff get 404.
- [x] 800 × 600 px at 24 × 36 inches gives about 17 DPI, a pixelation warning and Not Recommended. This is stricter than the "Needs Attention" example in the brief, because it falls far below the configured minimum.
- [x] A file with correct bleed passes; blurred, transparent, extremely small and edge-crowded files each give the right warning.
- [x] The PDF report downloads and was read page by page.
- [x] Attaching a check to an enquiry copies the file, links the result, and shows it to the admin. Attaching someone else's check is refused.

## Design Studio

- [x] Visitors can browse; only customers can open the editor. Category filters, search, popular and recent lists work.
- [x] In a real browser: add and edit text, font, size, colour, bold, italic, alignment, letter spacing, all eight shapes, colour, rotation, opacity, forward and backward, copy, paste, duplicate, delete, undo, redo, zoom, front and back, layer rename, hide, show and delete, upload image and logo, crop, background colour, image and removal, mouse dragging, and all preview modes with no console errors.
- [x] Each category's product mockup was checked by eye.
- [x] Saving keeps the name, size, template, JSON and preview. Outside image addresses, embedded data images, invalid JSON and oversized designs are refused.
- [x] Another customer cannot open, save, preview, duplicate, delete, revise or attach a design, or read its uploaded images (404).
- [x] Check Print Quality creates a result whose DPI comes from the design's lowest-resolution image. Submit for Printing opens the request form with the design attached.
- [x] A submitted design cannot be saved or deleted. Order creation, proof approval and admin review move it through Under Review, Approved and Rejected. New revision leaves the original unchanged.
- [x] Admin adds and edits categories and templates with no code change. Categories and templates in use cannot be deleted; inactive templates disappear from the gallery. Other roles get Access Denied.
- [x] At phone width the editor, checker, gallery, My Designs and result pages have no sideways scrolling.

## Express Printing

- [x] Missing date, too-early date, Sunday, invalid priority, disabled tier and full capacity are all refused on the server.
- [x] Posting approval fields with the enquiry form has no effect.
- [x] An urgent request shows the URGENT badge, date, priority and quantity, and notifies the admin.
- [x] Approve, reject (reason needed), suggest a date (customer accepts or declines) and convert to standard work, and the customer is notified. Internal notes stay hidden from the customer.
- [x] A quotation shows ₹5,000 + ₹750 = ₹5,750, GST ₹1,035, final ₹6,785. A posted percentage is ignored, and the percentage and minimum amount come from the settings.
- [x] A quotation cannot be sent while the request is undecided. A sent quotation keeps its price when settings change, and a customer cannot change amounts while accepting.
- [x] The order, invoice and print views carry the charge. Production and designers cannot change priority. An admin override changes the queue but not the price.
- [x] Orders sort most urgent first; time left, overdue and the schedule show. A changed date notifies the customer and shows on their order page. Public tracking shows priority with no prices.

## Website changes and existing data

- [x] No public or staff page mentions WhatsApp. The phone and email remain.
- [x] The homepage shows the two new sections.
- [x] The migration was applied to a copy of an older database holding 15 enquiries, 11 quotations, 9 orders and 6 invoices. Row counts and all amounts were unchanged, and all 64 pages for those records and the staff lists loaded with no false urgent flags and matching totals.

## Bauhaus design

- [x] 126 pages were each loaded at 1400, 768 and 375 px wide (378 loads, all scanned) as a logged-in admin and customer: public, sign-in, customer, staff, print and editor pages, with real data in many states. Each was measured for sideways overflow, broken images, old colours, rounded corners, shadows, wrong fonts, clipped text and text contrast below 4.5:1 (3:1 for large text).
- [x] After the fixes, a final recheck of staff tables and key pages at all three widths found no overflow, desktop table scrolling or squeezed columns.
- [x] Production staff pages were loaded at all three widths with no overflow, and show priority without override controls.
- [x] Home, services, templates, dashboard, order, enquiry, results, editor, invoice and notifications were reviewed by eye, plus phone layouts and the open mobile menus.
- [x] The 300-check automated run still passes after the restyle.

## Designer login

- [x] The designer account logs in and lands on Design jobs assigned to you, with no business figures. A wrong password is refused, and logout works.
- [x] The menu holds only Dashboard, My Jobs, Production Schedule and Portfolio Works, and every link opens.
- [x] 22 staff, admin and customer pages give Access Denied, and the enquiries API refuses.
- [x] Only assigned jobs appear. Another designer's job cannot be opened or messaged.
- [x] A job page shows proofs and priority, with no money, assignment, invoice or materials controls. Jumping to Delivered, recording materials, changing priority and invoicing are all refused.
- [x] Starting design, uploading a proof, refusing `.exe` and disguised files, viewing a proof, and messaging the customer all work, and the customer is notified.
- [x] When a customer asks for changes, the job returns to In Design, the designer is notified, the notification opens the job, the feedback shows, and version 2 uploads.
- [x] On an assigned job, the designer can open the customer's design, print files, print check and PDF report, but not the customer's editor or unrelated checks.
- [x] Portfolio works can be added, edited and deleted. A disguised image is refused.
- [x] Profile and notifications work.
- [x] 18 designer pages at 1400, 768 and 375 px (54 loads) had no overflow, broken images, old colours, rounded corners, wrong fonts or low contrast.

## Automated run

300 checks were run over HTTP against a copy of the database with email switched off, using an admin, designer, production user and two customers: 300 passed. The script was a temporary test tool and is not part of the project.

## Not tested

- [ ] Drag and drop with a real dragged file, and the editor by touch on a real phone (checked by emulated phone size and mouse only).
- [ ] Printing a real job from a Studio print file to confirm the on-paper result, and how well the blur and safe-margin thresholds suit real customer artwork.
- [ ] The PDF report on Linux hosting (fonts differ; tested on Windows).
- [ ] Browsers other than the built-in Chromium one, and how invoices and quotations look on real paper.
- [ ] The password recovery email restyle, because no email was sent during testing.

- [ ] With a SQL Server connection configured, run `dotnet ef database update` and verify the production profile starts. The checked-in migrations were generated for SQLite.
- [ ] Password recovery by email, which needs working SMTP settings.
- [ ] Replace placeholder contact data and images before demonstration.
