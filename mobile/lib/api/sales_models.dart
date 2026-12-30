/// Subscribers, allocations and payments as the API returns them. They mirror LandAdmin.Contracts/Sales.cs on the server.
library;

import 'map_models.dart';
import 'plot_state.dart';

double _money(Object? v) => (v as num).toDouble();
DateTime? _date(Object? v) => v == null ? null : DateTime.parse(v as String);
List<T> _list<T>(Object? v, T Function(Map<String, dynamic>) of) => [for (final j in v as List) of(j as Map<String, dynamic>)];

/// One piece of land inside an allocation.
class HeldParcel {
  HeldParcel.fromJson(Map<String, dynamic> j)
      : landId = j['landId'] as String,
        reference = j['reference'] as String,
        label = j['label'] as String,
        use = j['use'] as String?,
        squareMetres = _money(j['squareMetres']),
        estateId = j['estateId'] as String,
        estateName = (j['estateName'] as String).isEmpty ? j['estateReference'] as String : j['estateName'] as String;

  final String landId, reference, label;
  final String? use;
  final double squareMetres;
  final String estateId, estateName;
}

/// Land held by one subscriber at one agreed price.
class Allocation {
  Allocation.fromJson(Map<String, dynamic> j)
      : id = j['id'] as String,
        status = j['status'] as String,
        subscriberId = j['subscriberId'] as String,
        subscriberName = j['subscriberName'] as String,
        subscriberPhone = j['subscriberPhone'] as String,
        parcels = _list(j['parcels'], HeldParcel.fromJson),
        price = _money(j['price']),
        paid = _money(j['paid']),
        balance = _money(j['balance']),
        agreedOn = DateTime.parse(j['agreedOn'] as String),
        firstPayment = _money(j['firstPayment']),
        months = j['months'] as int,
        monthlyPayment = _money(j['monthlyPayment']),
        standing = j['standing'] as String,
        overdue = _money(j['overdue']),
        nextDueOn = _date(j['nextDueOn']),
        nextDueAmount = (j['nextDueAmount'] as num?)?.toDouble();

  final String id;

  /// Reserved, Allotted or Cancelled.
  final String status;
  final String subscriberId, subscriberName, subscriberPhone;
  final List<HeldParcel> parcels;
  final double price, paid, balance;
  final DateTime agreedOn;
  final double firstPayment;
  final int months;
  final double monthlyPayment;

  /// Paying, Overdue or Paid.
  final String standing;
  final double overdue;
  final DateTime? nextDueOn;
  final double? nextDueAmount;

  bool get isCancelled => status == 'Cancelled';
  double get squareMetres => parcels.fold(0, (s, p) => s + p.squareMetres);
  double get share => price <= 0 ? 1 : (paid / price).clamp(0, 1);
  PlotState get state => switch (standing) { 'Overdue' => PlotState.overdue, 'Paid' => PlotState.paid, _ => PlotState.paying };
}

class Payment {
  Payment.fromJson(Map<String, dynamic> j)
      : id = j['id'] as String,
        allocationId = j['allocationId'] as String,
        subscriberName = j['subscriberName'] as String,
        landReferences = (j['landReferences'] as List).cast<String>(),
        amount = _money(j['amount']),
        paidOn = DateTime.parse(j['paidOn'] as String),
        method = j['method'] as String,
        reference = j['reference'] as String?,
        payer = (j['payer'] as Map)['name'] as String,
        payerPhone = (j['payer'] as Map)['phone'] as String?,
        relationship = (j['payer'] as Map)['relationship'] as String?,
        bank = (j['payer'] as Map)['bank'] as String?,
        hasProof = j['hasEvidence'] as bool,
        isCancelled = j['voidedAt'] != null,
        cancelReason = j['voidReason'] as String?;

  final String id, allocationId, subscriberName;
  final List<String> landReferences;
  final double amount;
  final DateTime paidOn;
  final String method;
  final String? reference;
  final String payer;
  final String? payerPhone, relationship, bank;
  final bool hasProof, isCancelled;
  final String? cancelReason;
}

class Subscriber {
  Subscriber.fromJson(Map<String, dynamic> j)
      : id = j['id'] as String,
        name = j['name'] as String,
        phone = j['phone'] as String,
        email = j['email'] as String?,
        address = j['address'] as String?,
        kinName = j['nextOfKinName'] as String?,
        kinPhone = j['nextOfKinPhone'] as String?,
        parcelCount = j['parcelCount'] as int,
        squareMetres = _money(j['squareMetres']),
        balance = _money(j['balance']),
        overdue = _money(j['overdue']);

  final String id, name, phone;
  final String? email, address, kinName, kinPhone;
  final int parcelCount;
  final double squareMetres, balance, overdue;

  /// Null when they hold no land.
  PlotState? get state => parcelCount == 0
      ? null
      : overdue > 0
          ? PlotState.overdue
          : balance > 0
              ? PlotState.paying
              : PlotState.paid;
}

class SalesSummary {
  SalesSummary.fromJson(Map<String, dynamic> j)
      : paid = _money(j['paid']),
        balance = _money(j['balance']),
        overdue = _money(j['overdue']);
  final double paid, balance, overdue;
}

/// What a subscriber sees of one allocation of theirs.
class MyAllocation {
  MyAllocation.fromJson(Map<String, dynamic> j)
      : allocation = Allocation.fromJson(j['allocation'] as Map<String, dynamic>),
        map = EstateMap.fromJson(j['map'] as Map<String, dynamic>),
        payments = [
          for (final p in (j['payments'] as List).cast<Map<String, dynamic>>())
            (paidOn: DateTime.parse(p['paidOn'] as String), amount: _money(p['amount']), method: p['method'] as String, reference: p['reference'] as String?),
        ];

  final Allocation allocation;
  final EstateMap map;
  final List<({DateTime paidOn, double amount, String method, String? reference})> payments;
}

/// What waits for someone at the estate. Sales figures are empty for staff who may not see them.
class WorkWaiting {
  WorkWaiting.fromJson(Map<String, dynamic> j)
      : ready = j['readyToAllot'] as int,
        readyNames = (j['readyNames'] as List).cast<String>(),
        surveys = j['surveysToSign'] as int,
        surveyLands = (j['surveyLands'] as List).cast<String>(),
        overdue = j['overdue'] as int,
        mostOverdueName = j['mostOverdueName'] as String?,
        mostOverdue = _money(j['mostOverdueAmount']),
        plans = [for (final p in (j['plansToFinish'] as List).cast<Map<String, dynamic>>()) (id: p['planId'] as String, land: p['landName'] as String)];

  /// Reserved land that is fully paid for.
  final int ready;
  final List<String> readyNames;
  final int surveys;
  final List<String> surveyLands;
  final int overdue;
  final String? mostOverdueName;
  final double mostOverdue;
  final List<({String id, String land})> plans;

  bool get isEmpty => ready + surveys + overdue + plans.length == 0;
}

/// An allocation that is behind on its payment plan.
class LateAllocation {
  LateAllocation.fromJson(Map<String, dynamic> j)
      : allocation = Allocation.fromJson(j['allocation'] as Map<String, dynamic>),
        daysLate = j['daysLate'] as int,
        remindedAt = _date(j['remindedAt']);
  final Allocation allocation;
  final int daysLate;
  final DateTime? remindedAt;
}

/// The words of a payment reminder.
class Reminder {
  Reminder.fromJson(Map<String, dynamic> j)
      : phone = j['phone'] as String,
        message = j['message'] as String,
        canSend = j['canSend'] as bool,
        remindedAt = _date(j['remindedAt']);
  final String phone, message;

  /// False until the estate's service is connected to an SMS provider.
  final bool canSend;
  final DateTime? remindedAt;
}

/// Someone who brings buyers, with what they earned over all their sales.
class Realtor {
  Realtor.fromJson(Map<String, dynamic> j)
      : id = j['id'] as String,
        name = j['name'] as String,
        phone = j['phone'] as String,
        bank = j['bank'] as String?,
        accountNumber = j['accountNumber'] as String?,
        accountName = j['accountName'] as String?,
        rate = (j['rate'] as num?)?.toDouble(),
        isActive = j['isActive'] as bool,
        sales = j['sales'] as int,
        earned = _money(j['earned']),
        paid = _money(j['paid']),
        owed = _money(j['owed']),
        overpaid = _money(j['overpaid']);

  final String id, name, phone;
  final String? bank, accountNumber, accountName;

  /// Percent. Null for the company's usual rate.
  final double? rate;
  final bool isActive;
  final int sales;
  final double earned, paid, owed, overpaid;
}

/// The commission on one sale.
class SaleCommission {
  SaleCommission.fromJson(Map<String, dynamic> j)
      : rate = _money(j['rate']),
        earned = _money(j['earned']),
        paid = _money(j['paid']),
        owed = _money(j['owed']);
  final double rate, earned, paid, owed;
}

/// Commission the company has paid a realtor.
class Payout {
  Payout.fromJson(Map<String, dynamic> j)
      : id = j['id'] as String,
        amount = _money(j['amount']),
        paidOn = DateTime.parse(j['paidOn'] as String),
        method = j['method'] as String,
        reference = j['reference'] as String?,
        isCancelled = j['voidedAt'] != null;
  final String id;
  final double amount;
  final DateTime paidOn;
  final String method;
  final String? reference;
  final bool isCancelled;
}

class RealtorDetail {
  RealtorDetail.fromJson(Map<String, dynamic> j)
      : realtor = Realtor.fromJson(j['realtor'] as Map<String, dynamic>),
        sales = _list(j['sales'], (s) => (Allocation.fromJson(s['allocation'] as Map<String, dynamic>), SaleCommission.fromJson(s['commission'] as Map<String, dynamic>))),
        payouts = _list(j['payouts'], Payout.fromJson);
  final Realtor realtor;
  final List<(Allocation, SaleCommission)> sales;
  final List<Payout> payouts;
}
